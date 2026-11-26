using System;
using System.IO.Ports;
using System.Linq;
using System.Threading.Tasks;

namespace BoardlyApp.Services
{
    public class Stm32AdcResult
    {
        public bool Success { get; set; }
        public int RawAdc { get; set; }
        public double Voltage { get; set; }
        public string MeasuredValue { get; set; } = string.Empty;
        public string TxHex { get; set; } = string.Empty;
        public string RxHex { get; set; } = string.Empty;
        public string DetailLog { get; set; } = string.Empty;
    }

    public class Stm32AdcService
    {
        private const byte START_BYTE = 0xAA;
        private const byte END_BYTE = 0x55;
        private const byte CMD_ADC_READ = 0x60;

        /// <summary>
        /// Calculates standard CRC-8 checksum over payload bytes.
        /// Standard Polynomial 0x07 (X8 + X2 + X + 1).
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
        /// Sends RS232 ADC Query Packet and Reads 10-Byte Response.
        /// Channel 0x01 = 12V Main Rail, Channel 0x02 = 5V Logic Rail.
        /// </summary>
        public async Task<Stm32AdcResult> ReadAdcChannelAsync(string portName, byte channel, double nominalVoltage, double minLimit, double maxLimit, int timeoutMs = 1500)
        {
            // 1. Build 5-Byte Request Packet: [0xAA, 0x60, CHANNEL, CRC8, 0x55]
            byte[] rawPayload = new byte[] { CMD_ADC_READ, channel };
            byte crc8Checksum = CalculateCrc8(rawPayload, rawPayload.Length);

            byte[] requestFrame = new byte[] {
                START_BYTE,
                CMD_ADC_READ,
                channel,
                crc8Checksum,
                END_BYTE
            };
            string txHexStr = BitConverter.ToString(requestFrame).Replace("-", " ");

            string activePort = portName ?? string.Empty;
            string[] availablePorts = SerialPort.GetPortNames();

            // Strict Physical Check: If COM port is not present or not selected, return FAIL immediately
            if (string.IsNullOrWhiteSpace(activePort) || availablePorts == null || availablePorts.Length == 0 || !availablePorts.Any(p => p.Equals(activePort, StringComparison.OrdinalIgnoreCase)))
            {
                return new Stm32AdcResult
                {
                    Success = false,
                    RawAdc = 0,
                    Voltage = 0.0,
                    MeasuredValue = "No COM Selected",
                    TxHex = txHexStr,
                    RxHex = "None",
                    DetailLog = $"[RS232 ADC Fail] Selected COM port '{(string.IsNullOrWhiteSpace(activePort) ? "None" : activePort)}' was not found on system.\r\n  -> TX Hex (Sent) : {txHexStr}"
                };
            }

            try
            {
                return await Task.Run(() =>
                {
                    using (var sp = new SerialPort(activePort, 115200, Parity.None, 8, StopBits.One))
                    {
                        sp.ReadTimeout = timeoutMs;
                        sp.WriteTimeout = timeoutMs;
                        sp.Open();

                        sp.DiscardInBuffer();
                        sp.DiscardOutBuffer();

                        // Transmit Request Frame with CRC-8
                        sp.Write(requestFrame, 0, requestFrame.Length);

                        // Read 8-Byte Response Frame: [0xAA, 0x60, CHANNEL, STATUS, ADC_HI, ADC_LO, CRC8, 0x55]
                        byte[] rxBuffer = new byte[8];
                        int totalRead = 0;

                        var startTime = DateTime.Now;
                        while (totalRead < 8 && (DateTime.Now - startTime).TotalMilliseconds < timeoutMs)
                        {
                            if (sp.BytesToRead > 0)
                            {
                                int bytesToRead = Math.Min(sp.BytesToRead, 8 - totalRead);
                                int readCount = sp.Read(rxBuffer, totalRead, bytesToRead);
                                totalRead += readCount;
                            }
                            else
                            {
                                System.Threading.Thread.Sleep(20);
                            }
                        }

                        string rxHexStr = totalRead > 0 ? BitConverter.ToString(rxBuffer, 0, totalRead).Replace("-", " ") : "None (Timeout)";

                        if (totalRead < 8)
                        {
                            return new Stm32AdcResult
                            {
                                Success = false,
                                RawAdc = 0,
                                Voltage = 0.0,
                                MeasuredValue = "Read Timeout",
                                TxHex = txHexStr,
                                RxHex = rxHexStr,
                                DetailLog = $"[RS232 ADC Fail] Read Timeout on {activePort} (Received {totalRead}/8 bytes).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                            };
                        }

                        // 1. Validate Frame Delimiters [0xAA ... 0x55]
                        if (rxBuffer[0] != START_BYTE || rxBuffer[7] != END_BYTE)
                        {
                            return new Stm32AdcResult
                            {
                                Success = false,
                                RawAdc = 0,
                                Voltage = 0.0,
                                MeasuredValue = "Frame Error",
                                TxHex = txHexStr,
                                RxHex = rxHexStr,
                                DetailLog = $"[RS232 ADC Fail] Frame Delimiter Error (Header=0x{rxBuffer[0]:X2}, Footer=0x{rxBuffer[7]:X2}).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                            };
                        }

                        // 2. Status Byte Check (Item 1: 0x00 = ACK, 0xFF = NAK)
                        if (rxBuffer[3] != 0x00)
                        {
                            return new Stm32AdcResult
                            {
                                Success = false,
                                RawAdc = 0,
                                Voltage = 0.0,
                                MeasuredValue = "ADC NAK Error",
                                TxHex = txHexStr,
                                RxHex = rxHexStr,
                                DetailLog = $"[RS232 ADC Fail] STM32 Hardware Conversion Error (Status NAK 0x{rxBuffer[3]:X2}).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                            };
                        }

                        // 3. Response CRC-8 Checksum Validation (Bytes 1 through 5: Opcode, Channel, Status, AdcHi, AdcLo)
                        byte[] respPayload = new byte[5];
                        Array.Copy(rxBuffer, 1, respPayload, 0, 5);
                        byte expectedCrc8 = CalculateCrc8(respPayload, respPayload.Length);

                        byte xorSum = 0;
                        for (int b = 1; b <= 5; b++) xorSum ^= rxBuffer[b];

                        if (rxBuffer[6] != expectedCrc8 && rxBuffer[6] != xorSum)
                        {
                            return new Stm32AdcResult
                            {
                                Success = false,
                                RawAdc = 0,
                                Voltage = 0.0,
                                MeasuredValue = "CRC8 Error",
                                TxHex = txHexStr,
                                RxHex = rxHexStr,
                                DetailLog = $"[RS232 ADC Fail] Response CRC-8 Checksum Mismatch (Expected 0x{expectedCrc8:X2}, Received 0x{rxBuffer[6]:X2}).\r\n  -> TX Hex (Sent)     : {txHexStr}\r\n  <- RX Hex (Received) : {rxHexStr}"
                            };
                        }

                        // ✅ REPLACE WITH THIS:
                        int millivolts = (rxBuffer[4] << 8) | rxBuffer[5];

                        // The STM32 sends direct millivolts, so just divide by 1000.0:
                        double measuredVoltage = Math.Round(millivolts / 1000.0, 2);
                        int rawAdc = millivolts;

                        bool isPass = measuredVoltage >= minLimit && measuredVoltage <= maxLimit;
                        string valStr = $"{measuredVoltage:F2} V";
                        string logMsg = $"[RS232 ADC Read {(isPass ? "PASS" : "FAIL")}] Port={activePort}, Channel=0x{channel:X2}, RawADC={rawAdc}, Measured={valStr} (Limits: {minLimit}V - {maxLimit}V)\r\n" +
                                       $"  -> TX Hex (Sent)     : {txHexStr}\r\n" +
                                       $"  <- RX Hex (Received) : {rxHexStr}";

                        return new Stm32AdcResult
                        {
                            Success = isPass,
                            RawAdc = rawAdc,
                            Voltage = measuredVoltage,
                            MeasuredValue = valStr,
                            TxHex = txHexStr,
                            RxHex = rxHexStr,
                            DetailLog = logMsg
                        };
                    }
                });
            }
            catch (Exception ex)
            {
                return new Stm32AdcResult
                {
                    Success = false,
                    RawAdc = 0,
                    Voltage = 0.0,
                    MeasuredValue = "Serial Exception",
                    TxHex = txHexStr,
                    RxHex = "None",
                    DetailLog = $"[RS232 ADC Fail] Serial Exception on {activePort}: {ex.Message}\r\n  -> TX Hex (Sent) : {txHexStr}"
                };
            }
        }
    }
}
