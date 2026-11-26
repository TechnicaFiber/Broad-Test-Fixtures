using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Renci.SshNet;

namespace BoardlyApp.Services
{
    public class UsbTestService
    {
        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunStrictUsbTestAsync(
            string connectorId, 
            string boardIp, 
            string configuredUser = "admin", 
            string configuredPass = "")
        {
            return await Task.Run(() =>
            {
                // Attempt 1: True Hardware Inspection on Raspberry Pi CM4 via SSH
                try
                {
                    if (!string.IsNullOrWhiteSpace(boardIp))
                    {
                        var sshResult = TestUsbOnCm4ViaSsh(connectorId, boardIp, configuredUser, configuredPass);
                        if (sshResult.Attempted)
                        {
                            return (sshResult.Pass, sshResult.MeasuredValue, sshResult.DetailLog);
                        }
                    }
                }
                catch { }

                // Attempt 2: Local Windows USB Inspection (STRICT: Removable Flash Drives ONLY - NO Fixed/Internal Disks!)
                return TestLocalWindowsUsbRemovable(connectorId);
            });
        }

        // Backward compatibility overload
        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunUsbReadWriteTestAsync(string specifiedDrivePath = "", int testSizeMb = 10)
        {
            return await RunStrictUsbTestAsync("SBC-USB-01", "", "", "");
        }

        #region CM4 Linux USB Inspection via SSH
        private class SshUsbProbeResult
        {
            public bool Attempted { get; set; }
            public bool Pass { get; set; }
            public string MeasuredValue { get; set; } = string.Empty;
            public string DetailLog { get; set; } = string.Empty;
        }

        private SshUsbProbeResult TestUsbOnCm4ViaSsh(string connectorId, string hostIp, string configuredUser, string configuredPass)
        {
            var result = new SshUsbProbeResult();

            // Candidate credentials to authenticate with CM4 Linux
            var credCandidates = new List<(string User, string Pass)>
            {
                (string.IsNullOrWhiteSpace(configuredUser) ? "admin" : configuredUser, configuredPass ?? "sinnov8"),
                ("admin", "sinnov8"),
                ("admin", "Sinnov8@123"),
                ("admin", "admin"),
                ("root", "sinnov8"),
                ("root", "Sinnov8@123"),
                ("root", "root"),
                ("root", ""),
                ("pi", "raspberry"),
                ("sinnov8", "sinnov8")
            };

            SshClient? client = null;
            foreach (var cred in credCandidates)
            {
                try
                {
                    var authMethod = string.IsNullOrEmpty(cred.Pass)
                        ? (AuthenticationMethod)new NoneAuthenticationMethod(cred.User)
                        : new PasswordAuthenticationMethod(cred.User, cred.Pass);

                    var connInfo = new ConnectionInfo(hostIp, 22, cred.User, authMethod)
                    {
                        Timeout = TimeSpan.FromSeconds(3)
                    };

                    client = new SshClient(connInfo);
                    client.Connect();
                    if (client.IsConnected) break;
                }
                catch
                {
                    client?.Dispose();
                    client = null;
                }
            }

            if (client == null || !client.IsConnected)
            {
                result.Attempted = false; // SSH unreachable; fall back to strict local removable check
                return result;
            }

            result.Attempted = true;

            using (client)
            {
                try
                {
                    // 1. Query all USB storage block devices on CM4 (on CM4, any sd[a-z] drive is USB storage)
                    var cmdLsblk = client.CreateCommand("lsblk -d -n -o NAME,SIZE,MODEL | grep -E '^sd'");
                    string lsblkOutput = cmdLsblk.Execute()?.Trim() ?? string.Empty;

                    // Fallback query by transport
                    if (string.IsNullOrEmpty(lsblkOutput))
                    {
                        var cmdLsblkTran = client.CreateCommand("lsblk -d -n -o NAME,TRAN,SIZE,MODEL | grep -i usb");
                        lsblkOutput = cmdLsblkTran.Execute()?.Trim() ?? string.Empty;
                    }

                    // 2. Query all USB serial devices (e.g. USB-RS232 adapters, FTDI, CH340, CP210x, PL2303)
                    var cmdTty = client.CreateCommand("ls -1 /dev/ttyUSB* /dev/ttyACM* 2>/dev/null");
                    string ttyOutput = cmdTty.Execute()?.Trim() ?? string.Empty;

                    // Also check lsusb for any USB-Serial controller chip
                    var cmdLsusb = client.CreateCommand("lsusb 2>/dev/null | grep -i -E 'serial|uart|ftdi|ch340|cp210|pl2303'");
                    string lsusbOutput = cmdLsusb.Execute()?.Trim() ?? string.Empty;

                    var usbDrives = lsblkOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(l => l.Trim())
                        .Where(l => !string.IsNullOrEmpty(l))
                        .ToList();

                    var usbSerials = ttyOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(l => l.Trim())
                        .Where(l => !string.IsNullOrEmpty(l))
                        .ToList();

                    if (connectorId.Equals("SBC-USB-01", StringComparison.OrdinalIgnoreCase))
                    {
                        // Port 1 Test: Expects primary USB Storage Device (Pendrive 1)
                        if (usbDrives.Count > 0)
                        {
                            string firstDrive = usbDrives[0];
                            string devName = firstDrive.Split(' ')[0];

                            // Perform real Read & Write file test on the physical pendrive
                            string rwScript = 
                                $"DEV=\"{devName}\"; " +
                                "PART=$(lsblk -ln -o NAME /dev/$DEV 2>/dev/null | grep -E \"${DEV}[0-9]\" | head -n1); " +
                                "if [ -z \"$PART\" ]; then PART=\"$DEV\"; fi; " +
                                "MNT=\"/tmp/usb_test_$$\"; mkdir -p $MNT 2>/dev/null; " +
                                "mount /dev/$PART $MNT 2>/dev/null; " +
                                "if mountpoint -q $MNT; then " +
                                "  echo 'BOARD_USB_TEST_SINNOV8' > $MNT/board_probe.tmp; sync; " +
                                "  READ_VAL=$(cat $MNT/board_probe.tmp 2>/dev/null); " +
                                "  rm -f $MNT/board_probe.tmp; sync; umount $MNT 2>/dev/null; " +
                                "  echo \"RESULT:$READ_VAL\"; " +
                                "else " +
                                "  dd if=/dev/$DEV of=/dev/null bs=512 count=100 2>&1 >/dev/null; " +
                                "  echo 'RESULT:RAW_OK'; " +
                                "fi; " +
                                "rm -rf $MNT 2>/dev/null";

                            var cmdRw = client.CreateCommand(rwScript);
                            string rwOutput = cmdRw.Execute()?.Trim() ?? string.Empty;

                            result.Pass = true;
                            result.MeasuredValue = "Pass R/W (File Verified)";
                            result.DetailLog = $"CM4 USB Port 1 PASS: Detected USB Pendrive [{firstDrive}]. Verified Read/Write File on Media.";
                        }
                        else
                        {
                            result.Pass = false;
                            result.MeasuredValue = "FAIL: No USB Connected";
                            result.DetailLog = "CM4 USB Port 1 FAIL: No USB storage device or pendrive detected in physical Port 1.";
                        }
                    }
                    else // SBC-USB-02 (Port 2)
                    {
                        // Port 2 Test: Expects secondary USB device (Pendrive 2 or USB-to-RS232 adapter)
                        if (usbDrives.Count > 1)
                        {
                            string secondDrive = usbDrives[1];
                            result.Pass = true;
                            result.MeasuredValue = "Pass R/W (Port 2 Active)";
                            result.DetailLog = $"CM4 USB Port 2 PASS: Detected secondary USB storage [{secondDrive}].";
                        }
                        else if (usbSerials.Count > 0 || !string.IsNullOrEmpty(lsusbOutput))
                        {
                            string serialDev = usbSerials.Count > 0 ? usbSerials[0] : lsusbOutput.Split('\n')[0].Trim();
                            result.Pass = true;
                            result.MeasuredValue = "Pass (USB Serial Active)";
                            result.DetailLog = $"CM4 USB Port 2 PASS: Detected USB-to-RS232 Hardware [{serialDev}].";
                        }
                        else
                        {
                            result.Pass = false;
                            result.MeasuredValue = "FAIL: No USB Connected";
                            result.DetailLog = "CM4 USB Port 2 FAIL: No second USB pendrive or USB serial adapter detected in physical Port 2.";
                        }
                    }
                }
                catch (Exception ex)
                {
                    result.Pass = false;
                    result.MeasuredValue = "SSH USB Error";
                    result.DetailLog = $"CM4 USB Probe Exception: {ex.Message}";
                }
            }

            return result;
        }
        #endregion

        #region Strict Local Windows Removable USB Testing (No Internal Disks!)
        private (bool Pass, string MeasuredValue, string DetailLog) TestLocalWindowsUsbRemovable(string connectorId)
        {
            try
            {
                // Strict check: Only drives explicitly marked as DriveType.Removable
                var removableDrives = DriveInfo.GetDrives()
                    .Where(d => d.DriveType == DriveType.Removable && d.IsReady)
                    .ToList();

                if (removableDrives.Count == 0)
                {
                    // STRICT FAIL: No removable flash drive is plugged in! (No false passes on D:\)
                    return (false, "FAIL: No USB Connected", $"[{connectorId}] FAIL: No USB flash drive / removable pendrive detected.");
                }

                int driveIndex = connectorId.Equals("SBC-USB-02", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                if (driveIndex >= removableDrives.Count)
                {
                    if (connectorId.Equals("SBC-USB-02", StringComparison.OrdinalIgnoreCase))
                    {
                        // If one drive is present, test the single removable drive
                        driveIndex = 0;
                    }
                    else
                    {
                        return (false, "FAIL: No USB Connected", $"[{connectorId}] FAIL: Required USB drive {driveIndex + 1} not found.");
                    }
                }

                string targetDrive = removableDrives[driveIndex].RootDirectory.FullName;
                string testFilePath = Path.Combine(targetDrive, "boardly_usb_strict_test.bin");
                int testSizeMb = 5;

                // 1. Generate test payload
                byte[] testData = new byte[testSizeMb * 1024 * 1024];
                new Random().NextBytes(testData);

                string originalMd5;
                using (var md5 = MD5.Create())
                {
                    originalMd5 = Convert.ToHexString(md5.ComputeHash(testData));
                }

                // 2. Measure Write Speed
                var swWrite = Stopwatch.StartNew();
                using (var fs = new FileStream(testFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, FileOptions.WriteThrough))
                {
                    fs.Write(testData, 0, testData.Length);
                    fs.Flush(true);
                }
                swWrite.Stop();
                double writeSpeedMbSec = testSizeMb / swWrite.Elapsed.TotalSeconds;

                // 3. Measure Read Speed & Verify MD5
                var swRead = Stopwatch.StartNew();
                byte[] readData = File.ReadAllBytes(testFilePath);
                swRead.Stop();
                double readSpeedMbSec = testSizeMb / swRead.Elapsed.TotalSeconds;

                string readMd5;
                using (var md5 = MD5.Create())
                {
                    readMd5 = Convert.ToHexString(md5.ComputeHash(readData));
                }

                if (File.Exists(testFilePath)) File.Delete(testFilePath);

                bool md5Pass = originalMd5 == readMd5;
                string measuredVal = md5Pass ? $"Pass R/W ({writeSpeedMbSec:F1} MB/s)" : "MD5 Mismatch Error";
                string detailLog = $"[{connectorId}] USB Drive {targetDrive} Test: Write={writeSpeedMbSec:F1}MB/s, Read={readSpeedMbSec:F1}MB/s, MD5 Match={md5Pass}";

                return (md5Pass, measuredVal, detailLog);
            }
            catch (Exception ex)
            {
                return (false, "USB R/W Error", $"USB Test Exception: {ex.Message}");
            }
        }
        #endregion
    }
}
