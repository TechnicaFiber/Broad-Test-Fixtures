using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace BoardlyApp.Services
{
    public class Stm32GpioResult
    {
        public bool Success { get; set; }
        public byte Value { get; set; } // 0x01 High, 0x00 Low
        public string MeasuredValue { get; set; } = string.Empty;
        public string TxHex { get; set; } = string.Empty;
        public string RxHex { get; set; } = string.Empty;
        public string DetailLog { get; set; } = string.Empty;
    }

    public class Stm32GpioService
    {
        private const byte START_BYTE = 0xAA;
        private const byte END_BYTE = 0x55;
        private const byte ESCAPE_BYTE = 0x7D;
        private const byte ESCAPE_AA = 0x01;
        private const byte ESCAPE_55 = 0x02;
        private const byte ESCAPE_7D = 0x03;

        public const byte CMD_GPIO_READ = 0x50;
        public const byte CMD_GPIO_WRITE = 0x51;

        private static readonly object _serialLock = new();

        /// <summary>
        /// Standard CRC-8 Checksum calculation using polynomial 0x07 (X8 + X2 + X + 1).
        /// Matches standard STM32/AuroLab protocol checksums across BoardlyApp.
        /// </summary>
        public static byte CalculateCrc8(byte[] buffer, int length, byte polynomial = 0x07, byte initial = 0x00)
        {
            byte crc = initial;
            for (int i = 0; i < length; i++)
            {
                crc ^= buffer[i];
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 0x80) != 0)
                        crc = (byte)((crc << 1) ^ polynomial);
                    else
                        crc = (byte)(crc << 1);
                }
            }
            return crc;
        }

        /// <summary>
        /// Builds a frame with START_BYTE (0xAA), END_BYTE (0x55), CRC-8, and optional AuroLab byte escaping (0x7D).
        /// </summary>
        private static byte[] BuildPacket(byte commandId, byte[] payload)
        {
            List<byte> rawData = new() { commandId };
            if (payload != null && payload.Length > 0)
                rawData.AddRange(payload);

            byte crc = CalculateCrc8(rawData.ToArray(), rawData.Count);
            rawData.Add(crc);

            List<byte> packet = new() { START_BYTE };

            foreach (byte b in rawData)
            {
                if (b == START_BYTE)
                {
                    packet.Add(ESCAPE_BYTE);
                    packet.Add(ESCAPE_AA);
                }
                else if (b == END_BYTE)
                {
                    packet.Add(ESCAPE_BYTE);
                    packet.Add(ESCAPE_55);
                }
                else if (b == ESCAPE_BYTE)
                {
                    packet.Add(ESCAPE_BYTE);
                    packet.Add(ESCAPE_7D);
                }
                else
                {
                    packet.Add(b);
                }
            }

            packet.Add(END_BYTE);
            return packet.ToArray();
        }

        /// <summary>
        /// Sends RS232 GPIO Write Frame: [0xAA, 0x51, PORT, PIN, STATE, CRC8, 0x55]
        /// Expects Response Frame: [0xAA, 0x51, STATUS (0x00 ACK / 0xFF NAK), CRC8, 0x55]
        /// </summary>
        public async Task<Stm32GpioResult> WriteGpioPinAsync(string portName, byte port, byte pin, bool state, int timeoutMs = 1500)
        {
            byte stateByte = state ? (byte)0x01 : (byte)0x00;
            byte[] packet = BuildPacket(CMD_GPIO_WRITE, new byte[] { port, pin, stateByte });
            string txHexStr = BitConverter.ToString(packet).Replace("-", " ");

            string activePort = portName ?? string.Empty;
            string[] availablePorts = SerialPort.GetPortNames();

            if (string.IsNullOrWhiteSpace(activePort) || availablePorts == null || availablePorts.Length == 0 || !availablePorts.Any(p => p.Equals(activePort, StringComparison.OrdinalIgnoreCase)))
            {
                return new Stm32GpioResult
                {
                    Success = false,
                    Value = 0x00,
                    MeasuredValue = "No COM Selected",
                    TxHex = txHexStr,
                    RxHex = "None",
                    DetailLog = $"[GPIO Write Fail] Target COM port '{(string.IsNullOrWhiteSpace(activePort) ? "None" : activePort)}' not connected on system.\r\n  -> TX Hex (Sent) : {txHexStr}"
                };
            }

            try
            {
                return await Task.Run(() =>
                {
                    lock (_serialLock)
                    {
                        Thread.Sleep(30); // Guard delay to prevent serial buffer collision

                        using (var sp = new SerialPort(activePort, 115200, Parity.None, 8, StopBits.One))
                        {
                            sp.ReadTimeout = timeoutMs;
                            sp.WriteTimeout = timeoutMs;
                            sp.Open();

                            sp.DiscardInBuffer();
                            sp.DiscardOutBuffer();

                            sp.Write(packet, 0, packet.Length);

                            var (rawBytes, isTimedOut) = ReadFrameBytes(sp, timeoutMs);

                            string rxHexStr = "None (Timeout)";
                            if (rawBytes != null && rawBytes.Length > 0)
                            {
                                byte[] fullRxBytes = new byte[rawBytes.Length + 2];
                                fullRxBytes[0] = START_BYTE;
                                Array.Copy(rawBytes, 0, fullRxBytes, 1, rawBytes.Length);
                                fullRxBytes[fullRxBytes.Length - 1] = END_BYTE;
                                rxHexStr = BitConverter.ToString(fullRxBytes).Replace("-", " ");
                            }

                            if (isTimedOut || rawBytes == null || rawBytes.Length == 0)
                            {
                                return new Stm32GpioResult
                                {
                                    Success = false,
                                    Value = 0x00,
                                    MeasuredValue = "Read Timeout",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[GPIO Write Fail] Read Timeout on {activePort} (No valid frame received within {timeoutMs}ms).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            List<byte> unescaped = UnescapeBytes(rawBytes);
                            if (unescaped.Count < 3)
                            {
                                return new Stm32GpioResult
                                {
                                    Success = false,
                                    Value = 0x00,
                                    MeasuredValue = "Frame Error",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[GPIO Write Fail] Frame Payload Error (Unescaped length {unescaped.Count} < 3).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            byte respCmd = unescaped[0];
                            byte statusByte = unescaped[1];
                            byte receivedCrc = unescaped[unescaped.Count - 1];

                            if (statusByte != 0x00)
                            {
                                return new Stm32GpioResult
                                {
                                    Success = false,
                                    Value = 0x00,
                                    MeasuredValue = "GPIO NAK",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[GPIO Write Fail] Hardware Status NAK (0x{statusByte:X2}).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            byte[] crcData = unescaped.Take(unescaped.Count - 1).ToArray();
                            byte expectedCrc = CalculateCrc8(crcData, crcData.Length);
                            byte xorSum = (byte)crcData.Aggregate(0, (acc, b) => acc ^ b);

                            if (receivedCrc != expectedCrc && receivedCrc != xorSum)
                            {
                                return new Stm32GpioResult
                                {
                                    Success = false,
                                    Value = 0x00,
                                    MeasuredValue = "CRC8 Error",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[GPIO Write Fail] Response Checksum Mismatch (Recv=0x{receivedCrc:X2}, CRC8=0x{expectedCrc:X2}, XOR=0x{xorSum:X2}).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            string stateStr = state ? "High" : "Low";
                            string logMsg = $"[GPIO Write PASS] Port={activePort}, GPIO Port 0x{port:X2}, Pin 0x{pin:X2} set to {stateStr} (ACK 0x00)\r\n" +
                                           $"  -> TX Hex (Sent)     : {txHexStr}\r\n" +
                                           $"  <- RX Hex (Received) : {rxHexStr}";

                            return new Stm32GpioResult
                            {
                                Success = true,
                                Value = stateByte,
                                MeasuredValue = stateStr,
                                TxHex = txHexStr,
                                RxHex = rxHexStr,
                                DetailLog = logMsg
                            };
                        }
                    }
                });
            }
            catch (UnauthorizedAccessException uex)
            {
                return new Stm32GpioResult
                {
                    Success = false,
                    Value = 0x00,
                    MeasuredValue = "Port Locked",
                    TxHex = txHexStr,
                    RxHex = "None",
                    DetailLog = $"[GPIO Write Fail] Serial port '{activePort}' access denied or locked by another app ({uex.Message}).\r\n  -> TX Hex (Sent) : {txHexStr}"
                };
            }
            catch (Exception ex)
            {
                return new Stm32GpioResult
                {
                    Success = false,
                    Value = 0x00,
                    MeasuredValue = "Com Error",
                    TxHex = txHexStr,
                    RxHex = "None",
                    DetailLog = $"[GPIO Write Fail] Exception on {activePort}: {ex.Message}\r\n  -> TX Hex (Sent) : {txHexStr}"
                };
            }
        }

        /// <summary>
        /// Sends RS232 GPIO Read Frame: [0xAA, 0x50, PORT, PIN, CRC8, 0x55]
        /// Expects Response Frame: [0xAA, 0x50, STATUS (0x00 ACK), VALUE (0x01 High / 0x00 Low), CRC8, 0x55]
        /// </summary>
        public async Task<Stm32GpioResult> ReadGpioPinAsync(string portName, byte port, byte pin, int timeoutMs = 1500)
        {
            byte[] packet = BuildPacket(CMD_GPIO_READ, new byte[] { port, pin });
            string txHexStr = BitConverter.ToString(packet).Replace("-", " ");

            string activePort = portName ?? string.Empty;
            string[] availablePorts = SerialPort.GetPortNames();

            if (string.IsNullOrWhiteSpace(activePort) || availablePorts == null || availablePorts.Length == 0 || !availablePorts.Any(p => p.Equals(activePort, StringComparison.OrdinalIgnoreCase)))
            {
                return new Stm32GpioResult
                {
                    Success = false,
                    Value = 0x00,
                    MeasuredValue = "No COM Selected",
                    TxHex = txHexStr,
                    RxHex = "None",
                    DetailLog = $"[GPIO Read Fail] Target COM port '{(string.IsNullOrWhiteSpace(activePort) ? "None" : activePort)}' not connected on system.\r\n  -> TX Hex (Sent) : {txHexStr}"
                };
            }

            try
            {
                return await Task.Run(() =>
                {
                    lock (_serialLock)
                    {
                        Thread.Sleep(30); // Guard delay to prevent serial buffer collision

                        using (var sp = new SerialPort(activePort, 115200, Parity.None, 8, StopBits.One))
                        {
                            sp.ReadTimeout = timeoutMs;
                            sp.WriteTimeout = timeoutMs;
                            sp.Open();

                            sp.DiscardInBuffer();
                            sp.DiscardOutBuffer();

                            sp.Write(packet, 0, packet.Length);

                            var (rawBytes, isTimedOut) = ReadFrameBytes(sp, timeoutMs);

                            string rxHexStr = "None (Timeout)";
                            if (rawBytes != null && rawBytes.Length > 0)
                            {
                                byte[] fullRxBytes = new byte[rawBytes.Length + 2];
                                fullRxBytes[0] = START_BYTE;
                                Array.Copy(rawBytes, 0, fullRxBytes, 1, rawBytes.Length);
                                fullRxBytes[fullRxBytes.Length - 1] = END_BYTE;
                                rxHexStr = BitConverter.ToString(fullRxBytes).Replace("-", " ");
                            }

                            if (isTimedOut || rawBytes == null || rawBytes.Length == 0)
                            {
                                return new Stm32GpioResult
                                {
                                    Success = false,
                                    Value = 0x00,
                                    MeasuredValue = "Read Timeout",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[GPIO Read Fail] Read Timeout on {activePort} (No valid frame received within {timeoutMs}ms).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            List<byte> unescaped = UnescapeBytes(rawBytes);
                            if (unescaped.Count < 2)
                            {
                                return new Stm32GpioResult
                                {
                                    Success = false,
                                    Value = 0x00,
                                    MeasuredValue = "Frame Error",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[GPIO Read Fail] Frame Payload Error (Unescaped length {unescaped.Count} < 2).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            byte respCmd = unescaped[0];
                            byte readVal = unescaped[1];

                            if (readVal == 0xFF)
                            {
                                return new Stm32GpioResult
                                {
                                    Success = false,
                                    Value = 0x00,
                                    MeasuredValue = "GPIO NAK",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[GPIO Read Fail] Hardware Status NAK (0x{readVal:X2}).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            byte receivedCrc = unescaped[unescaped.Count - 1];

                            byte[] crcData = unescaped.Take(unescaped.Count - 1).ToArray();
                            byte expectedCrc = CalculateCrc8(crcData, crcData.Length);
                            byte xorSum = (byte)crcData.Aggregate(0, (acc, b) => acc ^ b);

                            if (receivedCrc != expectedCrc && receivedCrc != xorSum)
                            {
                                return new Stm32GpioResult
                                {
                                    Success = false,
                                    Value = readVal,
                                    MeasuredValue = "CRC8 Error",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[GPIO Read Fail] Response Checksum Mismatch (Recv=0x{receivedCrc:X2}, CRC8=0x{expectedCrc:X2}, XOR=0x{xorSum:X2}).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            string valStr = (readVal == 0x01) ? "High" : "Low";
                            string logMsg = $"[GPIO Read PASS] Port={activePort}, GPIO Port 0x{port:X2}, Pin 0x{pin:X2} Read State: {valStr}\r\n" +
                                           $"  -> TX Hex (Sent)     : {txHexStr}\r\n" +
                                           $"  <- RX Hex (Received) : {rxHexStr}";

                            return new Stm32GpioResult
                            {
                                Success = true,
                                Value = readVal,
                                MeasuredValue = valStr,
                                TxHex = txHexStr,
                                RxHex = rxHexStr,
                                DetailLog = logMsg
                            };
                        }
                    }
                });
            }
            catch (UnauthorizedAccessException uex)
            {
                return new Stm32GpioResult
                {
                    Success = false,
                    Value = 0x00,
                    MeasuredValue = "Port Locked",
                    TxHex = txHexStr,
                    RxHex = "None",
                    DetailLog = $"[GPIO Read Fail] Serial port '{activePort}' access denied or locked by another app ({uex.Message}).\r\n  -> TX Hex (Sent) : {txHexStr}"
                };
            }
            catch (Exception ex)
            {
                return new Stm32GpioResult
                {
                    Success = false,
                    Value = 0x00,
                    MeasuredValue = "Com Error",
                    TxHex = txHexStr,
                    RxHex = "None",
                    DetailLog = $"[GPIO Read Fail] Exception on {activePort}: {ex.Message}\r\n  -> TX Hex (Sent) : {txHexStr}"
                };
            }
        }

        /// <summary>
        /// Robust Frame Reader: Reads bytes from serial stream, searches for START_BYTE (0xAA) and END_BYTE (0x55).
        /// </summary>
        private static (byte[] RawFrame, bool IsTimedOut) ReadFrameBytes(SerialPort sp, int timeoutMs)
        {
            List<byte> buffer = new();
            bool insideFrame = false;
            var startTime = DateTime.Now;

            while ((DateTime.Now - startTime).TotalMilliseconds < timeoutMs)
            {
                if (sp.BytesToRead > 0)
                {
                    int b = sp.ReadByte();
                    if (b == -1) continue;

                    byte currentByte = (byte)b;

                    if (!insideFrame)
                    {
                        if (currentByte == START_BYTE)
                        {
                            insideFrame = true;
                            buffer.Clear();
                        }
                    }
                    else
                    {
                        if (currentByte == END_BYTE)
                        {
                            return (buffer.ToArray(), false);
                        }
                        else
                        {
                            buffer.Add(currentByte);
                        }
                    }
                }
                else
                {
                    Thread.Sleep(10);
                }
            }

            return (Array.Empty<byte>(), true);
        }

        /// <summary>
        /// Unescapes AuroLab escape sequence (0x7D 0x01 -> 0xAA, 0x7D 0x02 -> 0x55, 0x7D 0x03 -> 0x7D).
        /// </summary>
        private static List<byte> UnescapeBytes(byte[] rawPayload)
        {
            List<byte> unescaped = new();
            for (int i = 0; i < rawPayload.Length; i++)
            {
                if (rawPayload[i] == ESCAPE_BYTE && i + 1 < rawPayload.Length)
                {
                    byte next = rawPayload[++i];
                    if (next == ESCAPE_AA) unescaped.Add(START_BYTE);
                    else if (next == ESCAPE_55) unescaped.Add(END_BYTE);
                    else if (next == ESCAPE_7D) unescaped.Add(ESCAPE_BYTE);
                    else unescaped.Add(next);
                }
                else
                {
                    unescaped.Add(rawPayload[i]);
                }
            }
            return unescaped;
        }
    }
}
