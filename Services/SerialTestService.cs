using System;
using System.IO.Ports;
using System.Linq;
using System.Threading.Tasks;

namespace BoardlyApp.Services
{
    public class SerialTestService
    {
        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunSerialTestAsync(string connectorId, string portType)
        {
            await Task.Delay(300);

            string[] availablePorts = SerialPort.GetPortNames();

            if (availablePorts == null || availablePorts.Length == 0)
            {
                string valueStr = "No COM Port Detected";
                string log = $"[{connectorId}] {portType} Serial Loopback Test: FAIL - No active physical COM port found on system (Loopback unplugged)";
                return (false, valueStr, log);
            }

            // If COM ports exist, attempt sending "HellofromDebix" and reading back
            bool portPass = false;
            string lastError = "";

            // Determine target COM port based on connector (SBC-COM-01 -> COM15 / Channel A, SBC-COM-02 -> COM16 / Channel B)
            string preferredPort = connectorId.Contains("02") ? "COM16" : "COM15";

            // Only test ports that match target board ports or available ports matching target pattern
            var targetPorts = availablePorts.Where(p => p.Equals(preferredPort, StringComparison.OrdinalIgnoreCase) || p.Equals("COM15", StringComparison.OrdinalIgnoreCase) || p.Equals("COM16", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (targetPorts.Length == 0)
            {
                targetPorts = new[] { preferredPort };
            }

            foreach (string portName in targetPorts)
            {
                try
                {
                    using (var sp = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One))
                    {
                        sp.ReadTimeout = 400;
                        sp.WriteTimeout = 400;
                        sp.Open();

                        string sendStr = "HellofromDebix";
                        sp.Write(sendStr);
                        await Task.Delay(100);
                        string recStr = sp.ReadExisting();

                        if (recStr != null && recStr.Contains("HellofromDebix"))
                        {
                            portPass = true;
                            string val = $"{portName} (115200 Baud Pass)";
                            string detail = $"[{connectorId}] {portType} Serial Loopback Test: PASS - Sent='{sendStr}', Received='{recStr}' on {portName}";
                            return (true, val, detail);
                        }
                        else
                        {
                            lastError = $"Received string mismatch on {portName} (Sent='{sendStr}', Recv='{recStr}')";
                        }
                    }
                }
                catch (Exception ex)
                {
                    lastError = $"{portName}: {ex.Message}";
                }
            }

            string failVal = "COM Port Loopback Timeout";
            string failLog = $"[{connectorId}] {portType} Serial Loopback Test: FAIL - Serial loopback test failed on system COM ports ({lastError})";
            return (false, failVal, failLog);
        }
    }
}
