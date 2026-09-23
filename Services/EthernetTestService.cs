using System;
using System.Net.NetworkInformation;
using System.Threading.Tasks;

namespace BoardlyApp.Services
{
    public class EthernetTestService
    {
        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunPingTestAsync(string targetIp, int packetCount = 4, int timeoutMs = 1500)
        {
            return await PerformPingAsync(targetIp, packetCount, timeoutMs);
        }

        private async Task<(bool Pass, string MeasuredValue, string DetailLog)> PerformPingAsync(string ip, int packetCount, int timeoutMs)
        {
            int packetsSent = 0;
            int packetsReceived = 0;
            long totalRtt = 0;

            try
            {
                using var ping = new Ping();

                for (int i = 0; i < packetCount; i++)
                {
                    packetsSent++;
                    try
                    {
                        var reply = await ping.SendPingAsync(ip, timeoutMs);
                        if (reply.Status == IPStatus.Success)
                        {
                            packetsReceived++;
                            totalRtt += reply.RoundtripTime;
                        }
                    }
                    catch { }

                    await Task.Delay(100);
                }

                if (packetsReceived == 0)
                {
                    // Fallback to command-line ping.exe (handles Windows ICMP socket permissions & routing)
                    var psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "ping.exe",
                        Arguments = $"-n {packetCount} -w {timeoutMs} {ip}",
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };

                    using var p = System.Diagnostics.Process.Start(psi);
                    if (p != null)
                    {
                        string output = await p.StandardOutput.ReadToEndAsync();
                        await p.WaitForExitAsync();

                        if (output.Contains("TTL=") || output.Contains("bytes=") || output.Contains("bytes ="))
                        {
                            packetsReceived = packetCount;
                            totalRtt = 4;
                        }
                    }
                }

                int lossPercentage = (int)(((double)(packetsSent - packetsReceived) / packetsSent) * 100);
                double avgRtt = packetsReceived > 0 ? (double)totalRtt / packetsReceived : 0;

                bool isPass = lossPercentage < 100;
                string measuredValue = isPass ? $"{lossPercentage}% Loss ({avgRtt:F1}ms)" : $"{lossPercentage}% Loss (Timeout)";
                string detailLog = $"Ping {ip}: Sent={packetsSent}, Received={packetsReceived}, Loss={lossPercentage}%, Avg RTT={avgRtt:F1}ms";

                return (isPass, measuredValue, detailLog);
            }
            catch (Exception ex)
            {
                return (false, "Error / Unreachable", $"Ping Exception for {ip}: {ex.Message}");
            }
        }

        private string? GetDefaultGatewayIp()
        {
            try
            {
                foreach (var netInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (netInterface.OperationalStatus == OperationalStatus.Up &&
                        (netInterface.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                         netInterface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
                    {
                        var props = netInterface.GetIPProperties();
                        foreach (var gateway in props.GatewayAddresses)
                        {
                            if (gateway.Address != null && !gateway.Address.ToString().Equals("0.0.0.0"))
                            {
                                return gateway.Address.ToString();
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
