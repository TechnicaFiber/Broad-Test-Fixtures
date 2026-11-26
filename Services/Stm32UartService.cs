using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace BoardlyApp.Services
{
    public class Stm32UartResult
    {
        public bool Success { get; set; }
        public string EchoedData { get; set; } = string.Empty;
        public string MeasuredValue { get; set; } = string.Empty;
        public string TxHex { get; set; } = string.Empty;
        public string RxHex { get; set; } = string.Empty;
        public string DetailLog { get; set; } = string.Empty;
    }

    public class Stm32UartService
    {
        private const byte START_BYTE = 0xAA;
        private const byte END_BYTE = 0x55;
        private const byte ESCAPE_BYTE = 0x7D;
        private const byte ESCAPE_AA = 0x01;
        private const byte ESCAPE_55 = 0x02;
        private const byte ESCAPE_7D = 0x03;

        public const byte CMD_UART_LOOPBACK = 0x30;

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
        /// Transmits UART Loopback Request Packet: [0xAA, 0x30, UART_NUM, ASCII_DATA..., CRC8, 0x55]
        /// Expects Response Packet: [0xAA, 0x30, STATUS (0x00 ACK), ECHOED_BYTES..., CRC8, 0x55]
        /// </summary>
        public async Task<Stm32UartResult> RunUartLoopbackTestAsync(string portName, byte uartNumber, string dataToSend, int timeoutMs = 1500)
        {
            byte[] textPayload = Encoding.ASCII.GetBytes(dataToSend ?? "Hello");
            byte[] payload = new byte[1 + textPayload.Length];
            payload[0] = uartNumber;
            Array.Copy(textPayload, 0, payload, 1, textPayload.Length);

            byte[] requestFrame = BuildPacket(CMD_UART_LOOPBACK, payload);
            string txHexStr = BitConverter.ToString(requestFrame).Replace("-", " ");

            string activePort = portName ?? string.Empty;
            string[] availablePorts = SerialPort.GetPortNames();

            if (string.IsNullOrWhiteSpace(activePort) || availablePorts == null || availablePorts.Length == 0 || !availablePorts.Any(p => p.Equals(activePort, StringComparison.OrdinalIgnoreCase)))
            {
                return new Stm32UartResult
                {
                    Success = false,
                    EchoedData = "",
                    MeasuredValue = "No COM Selected",
                    TxHex = txHexStr,
                    RxHex = "None",
                    DetailLog = $"[UART Fail] Target COM port '{(string.IsNullOrWhiteSpace(activePort) ? "None" : activePort)}' not connected on system.\r\n  -> TX Hex (Sent) : {txHexStr}"
                };
            }

            try
            {
                return await Task.Run(() =>
                {
                    lock (_serialLock)
                    {
                        Thread.Sleep(30); // Guard delay between serial frames

                        using (var sp = new SerialPort(activePort, 115200, Parity.None, 8, StopBits.One))
                        {
                            sp.ReadTimeout = timeoutMs;
                            sp.WriteTimeout = timeoutMs;
                            sp.Open();

                            sp.DiscardInBuffer();
                            sp.DiscardOutBuffer();

                            sp.Write(requestFrame, 0, requestFrame.Length);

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
                                return new Stm32UartResult
                                {
                                    Success = false,
                                    EchoedData = "",
                                    MeasuredValue = "Read Timeout",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[UART Fail] Read Timeout on {activePort} (No valid response frame within {timeoutMs}ms).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            List<byte> unescaped = UnescapeBytes(rawBytes);
                            if (unescaped.Count < 3)
                            {
                                return new Stm32UartResult
                                {
                                    Success = false,
                                    EchoedData = "",
                                    MeasuredValue = "Frame Error",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[UART Fail] Response frame length error (Unescaped length {unescaped.Count} < 3).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            byte respCmd = unescaped[0];
                            byte statusByte = unescaped[1];

                            if (statusByte != 0x00)
                            {
                                return new Stm32UartResult
                                {
                                    Success = false,
                                    EchoedData = "",
                                    MeasuredValue = "UART NAK",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[UART Fail] Hardware returned Status NAK (0x{statusByte:X2}).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            byte receivedCrc = unescaped[unescaped.Count - 1];
                            byte[] crcData = unescaped.Take(unescaped.Count - 1).ToArray();
                            byte expectedCrc = CalculateCrc8(crcData, crcData.Length);
                            byte xorSum = (byte)crcData.Aggregate(0, (acc, b) => acc ^ b);

                            if (receivedCrc != expectedCrc && receivedCrc != xorSum)
                            {
                                return new Stm32UartResult
                                {
                                    Success = false,
                                    EchoedData = "",
                                    MeasuredValue = "CRC8 Error",
                                    TxHex = txHexStr,
                                    RxHex = rxHexStr,
                                    DetailLog = $"[UART Fail] Response Checksum Mismatch (Recv=0x{receivedCrc:X2}, CRC8=0x{expectedCrc:X2}, XOR=0x{xorSum:X2}).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                                };
                            }

                            string echoedStr = "";
                            if (unescaped.Count > 3)
                            {
                                byte[] echoBytes = unescaped.Skip(2).Take(unescaped.Count - 3).ToArray();
                                echoedStr = Encoding.ASCII.GetString(echoBytes);
                            }

                            bool isPass = string.Equals(echoedStr, dataToSend, StringComparison.Ordinal);
                            string valStr = isPass ? $"{echoedStr} (Pass)" : $"{echoedStr} (Mismatch)";
                            string logMsg = $"[UART Loopback {(isPass ? "PASS" : "FAIL")}] Port={activePort}, UART Ch={uartNumber}, Sent='{dataToSend}', Echoed='{echoedStr}'\r\n" +
                                           $"  -> TX Hex (Sent)     : {txHexStr}\r\n" +
                                           $"  <- RX Hex (Received) : {rxHexStr}";

                            return new Stm32UartResult
                            {
                                Success = isPass,
                                EchoedData = echoedStr,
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
                return new Stm32UartResult
                {
                    Success = false,
                    EchoedData = "",
                    MeasuredValue = "Port Locked",
                    DetailLog = $"[UART Fail] Serial port '{activePort}' access denied or locked ({uex.Message})."
                };
            }
            catch (Exception ex)
            {
                return new Stm32UartResult
                {
                    Success = false,
                    EchoedData = "",
                    MeasuredValue = "Com Error",
                    DetailLog = $"[UART Fail] Exception on {activePort}: {ex.Message}"
                };
            }
        }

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
