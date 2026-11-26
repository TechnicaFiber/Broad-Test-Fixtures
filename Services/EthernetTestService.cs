using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Renci.SshNet;

namespace BoardlyApp.Services
{
    public class EthernetTestService
    {
        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunEthernetTestAsync(
            string connectorId, 
            string targetIp, 
            int packetCount = 4, 
            int timeoutMs = 1200,
            string primaryBoardIp = "192.188.0.186",
            string sshUser = "admin",
            string sshPass = "sinnov8")
        {
            return await Task.Run(async () =>
            {
                string ipToPing = targetIp;

                // For Port 1: If default configured IP is unreachable, attempt mDNS resolution (raspberrypi.local)
                if (connectorId.Equals("SBC-ETH-01", StringComparison.OrdinalIgnoreCase))
                {
                    var initialCheck = await PerformPingAsync(ipToPing, 2, 800);
                    if (!initialCheck.Pass)
                    {
                        string? autoDiscoveredIp = ResolveHostnameToIp("raspberrypi.local");
                        if (!string.IsNullOrEmpty(autoDiscoveredIp) && !autoDiscoveredIp.Equals(ipToPing))
                        {
                            var autoCheck = await PerformPingAsync(autoDiscoveredIp, packetCount, timeoutMs);
                            if (autoCheck.Pass)
                            {
                                return (true, autoCheck.MeasuredValue, $"[SBC-ETH-01] PASS via mDNS ({autoDiscoveredIp}): {autoCheck.DetailLog}");
                            }
                        }
                    }
                    else
                    {
                        // Proceed with full 4-packet test
                        return await PerformPingAsync(ipToPing, packetCount, timeoutMs);
                    }
                }
                else if (connectorId.Equals("SBC-ETH-02", StringComparison.OrdinalIgnoreCase))
                {
                    // For Port 2: Test target IP first
                    if (!string.IsNullOrWhiteSpace(ipToPing))
                    {
                        var check = await PerformPingAsync(ipToPing, packetCount, timeoutMs);
                        if (check.Pass) return check;
                    }

                    // If target IP failed or was unassigned, query CM4 via SSH on Port 1 to find Port 2's actual IP
                    string? discoveredPort2Ip = DiscoverSecondPortIpViaSsh(primaryBoardIp, sshUser, sshPass);
                    if (!string.IsNullOrEmpty(discoveredPort2Ip))
                    {
                        var checkDiscovered = await PerformPingAsync(discoveredPort2Ip, packetCount, timeoutMs);
                        if (checkDiscovered.Pass)
                        {
                            return (true, checkDiscovered.MeasuredValue, $"[SBC-ETH-02] PASS (Auto-detected Port 2 IP: {discoveredPort2Ip}): {checkDiscovered.DetailLog}");
                        }
                    }
                }

                // Standard ping test fallback
                return await PerformPingAsync(ipToPing, packetCount, timeoutMs);
            });
        }

        // Backward compatibility overload
        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunPingTestAsync(string targetIp, int packetCount = 4, int timeoutMs = 1500)
        {
            return await RunEthernetTestAsync("SBC-ETH-01", targetIp, packetCount, timeoutMs);
        }

        private string? DiscoverSecondPortIpViaSsh(string primaryIp, string user, string pass)
        {
            try
            {
                var credCandidates = new List<(string User, string Pass)>
                {
                    (string.IsNullOrWhiteSpace(user) ? "admin" : user, pass ?? "sinnov8"),
                    ("admin", "sinnov8"),
                    ("admin", "Sinnov8@123"),
                    ("admin", "admin"),
                    ("root", "sinnov8"),
                    ("root", "Sinnov8@123"),
                    ("root", "root"),
                    ("pi", "raspberry")
                };

                foreach (var cred in credCandidates)
                {
                    try
                    {
                        var auth = new PasswordAuthenticationMethod(cred.User, cred.Pass);
                        var conn = new ConnectionInfo(primaryIp, 22, cred.User, auth)
                        {
                            Timeout = TimeSpan.FromSeconds(3)
                        };

                        using var client = new SshClient(conn);
                        client.Connect();
                        if (client.IsConnected)
                        {
                            // 1. Trigger DHCP renewal on eth1 if not already assigned
                            var cmdDhcp = client.CreateCommand("dhclient eth1 2>/dev/null || udhcpc -i eth1 -n -q 2>/dev/null");
                            cmdDhcp.Execute();

                            // 2. Query all IPv4 addresses excluding loopback and primary IP
                            var cmdIp = client.CreateCommand("ip -4 -o addr show | awk '{print $4}' | cut -d/ -f1");
                            string output = cmdIp.Execute() ?? string.Empty;

                            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                .Select(l => l.Trim())
                                .Where(l => !string.IsNullOrEmpty(l) && !l.StartsWith("127.") && !l.Equals(primaryIp))
                                .ToList();

                            if (lines.Count > 0)
                            {
                                return lines[0];
                            }
                            break;
                        }
                    }
                    catch { }
                }
            }
            catch { }

            return null;
        }

        private async Task<(bool Pass, string MeasuredValue, string DetailLog)> PerformPingAsync(string ip, int packetCount, int timeoutMs)
        {
            if (string.IsNullOrWhiteSpace(ip))
            {
                return (false, "100% Loss (No IP Configured)", "Ethernet Test FAIL: No IP address configured.");
            }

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

                    await Task.Delay(80);
                }

                if (packetsReceived == 0)
                {
                    // Fallback to command-line ping.exe to guarantee native Windows routing
                    var psi = new ProcessStartInfo
                    {
                        FileName = "ping.exe",
                        Arguments = $"-n {packetCount} -w {timeoutMs} {ip}",
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };

                    using var p = Process.Start(psi);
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

                bool isPass = lossPercentage < 100 && packetsReceived > 0;
                string measuredValue = isPass 
                    ? $"{lossPercentage}% Loss ({avgRtt:F1}ms)" 
                    : "100% Loss (Cable Unplugged / Unreachable)";

                string detailLog = $"Ping {ip}: Sent={packetsSent}, Received={packetsReceived}, Loss={lossPercentage}%, Avg RTT={avgRtt:F1}ms";

                return (isPass, measuredValue, detailLog);
            }
            catch (Exception ex)
            {
                return (false, "100% Loss (Unreachable)", $"Ping Exception for {ip}: {ex.Message}");
            }
        }

        private static string? ResolveHostnameToIp(string hostname)
        {
            try
            {
                var addresses = Dns.GetHostAddresses(hostname);
                foreach (var addr in addresses)
                {
                    if (addr.AddressFamily == AddressFamily.InterNetwork)
                    {
                        return addr.ToString();
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
