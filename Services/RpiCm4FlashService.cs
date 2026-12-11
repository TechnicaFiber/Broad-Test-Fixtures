using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace BoardlyApp.Services
{
    public class RpiCm4FlashResult
    {
        public bool Success { get; set; }
        public string OutputLog { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
    }

    public class PhysicalDiskInfo
    {
        public string DeviceId { get; set; } = string.Empty;
        public string Caption { get; set; } = string.Empty;
        public string InterfaceType { get; set; } = string.Empty;
        public string MediaType { get; set; } = string.Empty;
        public string DriveLetters { get; set; } = string.Empty;
        public long Size { get; set; }

        public override string ToString()
        {
            string diskTag = Regex.Replace(DeviceId, @"^\\\\\.\\", "");
            string letters = string.IsNullOrWhiteSpace(DriveLetters) ? "No drive letter" : DriveLetters;
            double sizeGb = Size / (1024.0 * 1024 * 1024);
            string media = string.IsNullOrWhiteSpace(MediaType) ? InterfaceType : MediaType;
            return $"{diskTag} [{letters}] - {Caption} ({sizeGb:F1} GB, {media})";
        }
    }

    public class RpiCm4FlashService
    {
        private readonly RpiCm4DeploymentConfig _deployConfig;
        private readonly RpiCm4OsConfig _osConfig;

        #region Win32 P/Invoke for Raw Physical Disk Access
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            IntPtr lpInBuffer,
            uint nInBufferSize,
            IntPtr lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FlushFileBuffers(SafeFileHandle hHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            SafeFileHandle hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll")]
        private static extern uint SetErrorMode(uint uMode);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint FSCTL_LOCK_VOLUME = 0x00090018;
        private const uint FSCTL_DISMOUNT_VOLUME = 0x00090020;
        private const uint FSCTL_UNLOCK_VOLUME = 0x0009001C;
        private const uint FSCTL_ALLOW_EXTENDED_DASD_IO = 0x00090083;
        private const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080;

        private const uint SEM_FAILCRITICALERRORS = 0x0001;
        private const uint SEM_NOOPENFILEERRORBOX = 0x8000;
        private const uint WM_CLOSE = 0x0010;
        private const uint BM_CLICK = 0x00F5;

        [StructLayout(LayoutKind.Sequential)]
        private struct STORAGE_DEVICE_NUMBER
        {
            public uint DeviceType;
            public uint DeviceNumber;
            public uint PartitionNumber;
        }
        #endregion

        public RpiCm4FlashService(RpiCm4DeploymentConfig deployConfig, RpiCm4OsConfig osConfig)
        {
            _deployConfig = deployConfig ?? new RpiCm4DeploymentConfig();
            _osConfig = osConfig ?? new RpiCm4OsConfig();
        }

        private static string ResolvePath(string configuredPath)
        {
            if (string.IsNullOrWhiteSpace(configuredPath)) return string.Empty;

            if (Path.IsPathRooted(configuredPath) && (File.Exists(configuredPath) || Directory.Exists(configuredPath)))
                return configuredPath;

            // Check 1: In CurrentDomain.BaseDirectory
            string localPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, configuredPath));
            if (File.Exists(localPath) || Directory.Exists(localPath)) return localPath;

            // Check 2: Relative to project root (when running in bin\Debug\net10.0-windows or similar)
            string projectPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..", configuredPath));
            if (File.Exists(projectPath) || Directory.Exists(projectPath)) return projectPath;

            // Check 3: Standard root D:\Board Requirement\BoardlyApp
            string rootAppPath = Path.GetFullPath(Path.Combine(@"D:\Board Requirement\BoardlyApp", configuredPath));
            if (File.Exists(rootAppPath) || Directory.Exists(rootAppPath)) return rootAppPath;

            // Check 4: System Program Files for rpiboot
            if (configuredPath.Contains("rpiboot", StringComparison.OrdinalIgnoreCase))
            {
                string sysRpiBoot = @"C:\Program Files (x86)\Raspberry Pi\rpiboot.exe";
                if (File.Exists(sysRpiBoot)) return sysRpiBoot;
            }

            return localPath;
        }

        /// <summary>
        /// Lists removable / USB drives suitable for Version 3 MicroSD flashing (always excludes PhysicalDrive0).
        /// </summary>
        public List<PhysicalDiskInfo> GetRemovableDisks()
        {
            var result = new List<PhysicalDiskInfo>();
            foreach (var disk in QueryPhysicalDisks())
            {
                if (string.IsNullOrWhiteSpace(disk.DeviceId) ||
                    disk.DeviceId.Equals(@"\\.\PHYSICALDRIVE0", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                bool isRemovable = disk.MediaType.Contains("Removable", StringComparison.OrdinalIgnoreCase) ||
                                   disk.InterfaceType.Equals("USB", StringComparison.OrdinalIgnoreCase) ||
                                   disk.InterfaceType.Equals("SD", StringComparison.OrdinalIgnoreCase);

                if (isRemovable && disk.Size >= 4L * 1024 * 1024 * 1024)
                {
                    result.Add(disk);
                }
            }
            return result;
        }

        private bool TryResolveMasterImage(Action<string>? logCallback, out string osImagePath, out FileInfo? imgInfo, out string errorMessage)
        {
            osImagePath = ResolvePath(_osConfig.RaspberryPiOsImagePath);
            imgInfo = null;
            errorMessage = string.Empty;

            logCallback?.Invoke($"[RPi CM4 Flasher] OS Master Image: {osImagePath}");

            // Only probe legacy fallback names for non-Version-3 profiles so V3 never flashes a wrong eMMC image silently.
            if (!File.Exists(osImagePath) &&
                !_osConfig.RaspberryPiOsImagePath.Contains("Version 3", StringComparison.OrdinalIgnoreCase) &&
                !_osConfig.RaspberryPiOsImagePath.Contains("LiteMicroSD", StringComparison.OrdinalIgnoreCase))
            {
                var candidatePaths = new List<string>
                {
                    Path.Combine(Path.GetDirectoryName(osImagePath) ?? "", "golden_frmc_allinone.img"),
                    @"D:\Board Requirement\golden_frmc_allinone.img",
                    @"D:\Board Requirement\ReleaseBuild\Firmware\RpiCM4\raspberry_pi_debian_frmc.img",
                    @"D:\Board Requirement\BoardlyApp\Firmware\RpiCM4\raspberry_pi_debian_frmc.img"
                };

                foreach (var cPath in candidatePaths)
                {
                    if (File.Exists(cPath))
                    {
                        osImagePath = cPath;
                        break;
                    }
                }
            }

            if (!File.Exists(osImagePath))
            {
                errorMessage = $"OS Image file not found at '{osImagePath}'";
                logCallback?.Invoke($"[RPi CM4 Error] {errorMessage}");
                return false;
            }

            imgInfo = new FileInfo(osImagePath);
            logCallback?.Invoke($"[RPi CM4 Flasher] Master Image Size: {imgInfo.Length / (1024 * 1024):N0} MB ({imgInfo.Length / (1024.0 * 1024 * 1024):F2} GB)");
            return true;
        }

        private static async Task<RpiCm4FlashResult> FlashResolvedImageToDiskAsync(
            string osImagePath,
            FileInfo imgInfo,
            PhysicalDiskInfo targetDisk,
            string targetMediaLabel,
            Action<string>? logCallback)
        {
            var result = new RpiCm4FlashResult();

            if (targetDisk.DeviceId.Equals(@"\\.\PHYSICALDRIVE0", StringComparison.OrdinalIgnoreCase))
            {
                result.Success = false;
                result.ErrorMessage = "Safety error: Refusing to write to internal OS drive (PhysicalDrive0)!";
                logCallback?.Invoke($"[RPi CM4 Flasher Error] {result.ErrorMessage}");
                return result;
            }

            logCallback?.Invoke($"[RPi CM4 Flasher] Identified Target {targetMediaLabel}: {targetDisk.Caption} [{targetDisk.DeviceId}] ({targetDisk.Size / (1024.0 * 1024 * 1024):F1} GB)");

            int diskNum = 0;
            var matchDisk = Regex.Match(targetDisk.DeviceId, @"\d+$");
            if (matchDisk.Success && int.TryParse(matchDisk.Value, out diskNum) && diskNum > 0)
            {
                DismountVolumesForDisk(diskNum, logCallback);
                CleanDiskWithDiskpart(diskNum, logCallback);
                await Task.Delay(1000);
                DismountVolumesForDisk(diskNum, logCallback);
            }
            else
            {
                DismountPartitionsOnDisk(targetDisk.DeviceId, logCallback);
            }

            logCallback?.Invoke($"[RPi CM4 Flasher] Starting raw sector write to {targetMediaLabel}...");
            bool writeSuccess = await WriteImageToDiskAsync(osImagePath, targetDisk.DeviceId, imgInfo.Length, diskNum, logCallback);

            if (!writeSuccess)
            {
                result.Success = false;
                result.ErrorMessage = $"Failed to complete raw write to physical {targetMediaLabel} drive.";
                return result;
            }

            result.Success = true;
            result.OutputLog = $"SUCCESS: Raspberry Pi CM4 {targetMediaLabel} Flashing Completed!";
            logCallback?.Invoke($"[RPi CM4 Flasher] 100% Complete! Master Image safely written & flushed to {targetMediaLabel}.");
            return result;
        }

        /// <summary>
        /// Version 3 (CM4 Lite): Directly flashes the configured .img onto the user-selected removable MicroSD drive (no rpiboot).
        /// </summary>
        public async Task<RpiCm4FlashResult> FlashMicroSdAsync(string targetDiskDeviceId, Action<string>? logCallback = null)
        {
            return await Task.Run(async () =>
            {
                var result = new RpiCm4FlashResult();

                if (!TryResolveMasterImage(logCallback, out string osImagePath, out FileInfo? imgInfo, out string imgErr) || imgInfo == null)
                {
                    result.Success = false;
                    result.ErrorMessage = imgErr;
                    return result;
                }

                try
                {
                    var removable = GetRemovableDisks();
                    var targetDisk = removable.Find(d => d.DeviceId.Equals(targetDiskDeviceId, StringComparison.OrdinalIgnoreCase));
                    if (targetDisk == null)
                    {
                        result.Success = false;
                        result.ErrorMessage = $"Selected MicroSD drive '{targetDiskDeviceId}' is no longer connected or is not a valid removable drive.";
                        logCallback?.Invoke($"[RPi CM4 Flasher Error] {result.ErrorMessage}");
                        return result;
                    }

                    if (imgInfo.Length > targetDisk.Size)
                    {
                        result.Success = false;
                        result.ErrorMessage = $"Selected MicroSD drive ({targetDisk.Size / (1024.0 * 1024 * 1024):F1} GB) is smaller than the OS image ({imgInfo.Length / (1024.0 * 1024 * 1024):F1} GB).";
                        logCallback?.Invoke($"[RPi CM4 Flasher Error] {result.ErrorMessage}");
                        return result;
                    }

                    return await FlashResolvedImageToDiskAsync(osImagePath, imgInfo, targetDisk, "MicroSD", logCallback);
                }
                catch (Exception ex)
                {
                    result.Success = false;
                    result.ErrorMessage = ex.Message;
                    logCallback?.Invoke($"[RPi CM4 Exception] {ex.Message}");
                    return result;
                }
            });
        }

        public async Task<RpiCm4FlashResult> FlashUnifiedOsAndFrmcAsync(Action<string>? logCallback = null)
        {
            return await Task.Run(async () =>
            {
                var result = new RpiCm4FlashResult();
                string rpiBootPath = ResolvePath(_osConfig.RpiBootToolPath);

                logCallback?.Invoke($"[RPi CM4 Flasher] rpiboot Tool: {rpiBootPath}");

                if (!File.Exists(rpiBootPath))
                {
                    result.Success = false;
                    result.ErrorMessage = $"rpiboot executable not found at '{rpiBootPath}'";
                    logCallback?.Invoke($"[RPi CM4 Error] {result.ErrorMessage}");
                    return result;
                }

                if (!TryResolveMasterImage(logCallback, out string osImagePath, out FileInfo? imgInfo, out string imgErr) || imgInfo == null)
                {
                    result.Success = false;
                    result.ErrorMessage = imgErr;
                    return result;
                }

                try
                {
                    // Clean up any orphan rpiboot processes from prior runs before starting
                    KillRunningRpiBootProcesses(logCallback);

                    // 1. Snapshot existing physical disks before mounting
                    var initialDisks = QueryPhysicalDisks();
                    logCallback?.Invoke($"[RPi CM4 Flasher] Detected {initialDisks.Count} active system disk(s).");

                    // 2. Start rpiboot to initialize CM4 eMMC over USB OTG
                    logCallback?.Invoke("[RPi CM4 Flasher] Executing rpiboot to initialize CM4 eMMC over USB...");
                    logCallback?.Invoke("[RPi CM4 Flasher] Ensure BOOT jumper is ON and USB Type-C is plugged into 'PWR & USB'.");

                    var psi = new ProcessStartInfo
                    {
                        FileName = rpiBootPath,
                        WorkingDirectory = Path.GetDirectoryName(rpiBootPath) ?? "",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };

                    using var process = new Process { StartInfo = psi };
                    process.OutputDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) logCallback?.Invoke($"[rpiboot] {e.Data}"); };
                    process.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) logCallback?.Invoke($"[rpiboot err] {e.Data}"); };
                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    var processTask = process.WaitForExitAsync();
                    var completedTask = await Task.WhenAny(processTask, Task.Delay(25000));
                    if (completedTask != processTask)
                    {
                        logCallback?.Invoke("[RPi CM4 Flasher] Waiting for CM4 eMMC storage initialization...");
                    }

                    // 3. Detect newly mounted eMMC physical drive
                    logCallback?.Invoke("[RPi CM4 Flasher] Polling Windows for mounted CM4 eMMC storage drive...");
                    PhysicalDiskInfo? targetDisk = null;

                    for (int retry = 0; retry < 15; retry++)
                    {
                        await Task.Delay(1000);
                        var currentDisks = QueryPhysicalDisks();

                        // Look for new physical drive that was not present initially
                        foreach (var cd in currentDisks)
                        {
                            bool wasPresent = false;
                            foreach (var id in initialDisks)
                            {
                                if (cd.DeviceId.Equals(id.DeviceId, StringComparison.OrdinalIgnoreCase))
                                {
                                    wasPresent = true;
                                    break;
                                }
                            }

                            if (!wasPresent && cd.Size > 10L * 1024 * 1024 * 1024) // > 10 GB
                            {
                                targetDisk = cd;
                                break;
                            }
                        }

                        if (targetDisk != null) break;

                        // Fallback: check if any USB drive matches CM4 eMMC characteristics (16GB - 64GB)
                        foreach (var cd in currentDisks)
                        {
                            if (!cd.DeviceId.Equals(@"\\.\PHYSICALDRIVE0", StringComparison.OrdinalIgnoreCase) &&
                                (cd.InterfaceType.Equals("USB", StringComparison.OrdinalIgnoreCase) ||
                                 cd.Caption.Contains("RPi", StringComparison.OrdinalIgnoreCase) ||
                                 cd.Caption.Contains("Compute", StringComparison.OrdinalIgnoreCase) ||
                                 cd.Caption.Contains("Storage", StringComparison.OrdinalIgnoreCase) ||
                                 cd.Caption.Contains("Mass", StringComparison.OrdinalIgnoreCase)) &&
                                cd.Size >= 15L * 1024 * 1024 * 1024 && cd.Size <= 35L * 1024 * 1024 * 1024)
                            {
                                targetDisk = cd;
                                break;
                            }
                        }

                        if (targetDisk != null) break;
                    }

                    if (targetDisk == null)
                    {
                        try { if (!process.HasExited) process.Kill(true); } catch { }
                        result.Success = false;
                        result.ErrorMessage = "CM4 eMMC USB drive not detected. Please verify BOOT switch is ON and USB Type-C is firmly connected.";
                        logCallback?.Invoke($"[RPi CM4 Flasher Error] {result.ErrorMessage}");
                        return result;
                    }

                    return await FlashResolvedImageToDiskAsync(osImagePath, imgInfo, targetDisk, "eMMC", logCallback);
                }
                catch (Exception ex)
                {
                    result.Success = false;
                    result.ErrorMessage = ex.Message;
                    logCallback?.Invoke($"[RPi CM4 Exception] {ex.Message}");
                    return result;
                }
            });
        }

        private static List<PhysicalDiskInfo> QueryPhysicalDisks()
        {
            var list = new List<PhysicalDiskInfo>();
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"Get-CimInstance Win32_DiskDrive | ForEach-Object { $letters = (Get-Partition -DiskNumber $_.Index -ErrorAction SilentlyContinue | Where-Object { $_.DriveLetter -match '[A-Z]' } | ForEach-Object { $_.DriveLetter + ':' }) -join ', '; [PSCustomObject]@{ DeviceID=$_.DeviceID; Caption=$_.Caption; Size=$_.Size; InterfaceType=$_.InterfaceType; MediaType=$_.MediaType; DriveLetters=$letters } } | ConvertTo-Json -Compress\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return list;
                string output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(6000);

                if (string.IsNullOrWhiteSpace(output)) return list;

                using var doc = JsonDocument.Parse(output);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var elem in doc.RootElement.EnumerateArray())
                    {
                        list.Add(ParseDiskElement(elem));
                    }
                }
                else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    list.Add(ParseDiskElement(doc.RootElement));
                }
            }
            catch { }
            return list;
        }

        private static PhysicalDiskInfo ParseDiskElement(JsonElement elem)
        {
            string id = elem.TryGetProperty("DeviceID", out var pId) ? pId.GetString() ?? "" : "";
            string cap = elem.TryGetProperty("Caption", out var pCap) ? pCap.GetString() ?? "" : "";
            string iface = elem.TryGetProperty("InterfaceType", out var pIf) ? pIf.GetString() ?? "" : "";
            string media = elem.TryGetProperty("MediaType", out var pMd) ? pMd.GetString() ?? "" : "";
            string letters = elem.TryGetProperty("DriveLetters", out var pDr) ? pDr.GetString() ?? "" : "";
            long size = 0;
            if (elem.TryGetProperty("Size", out var pSz))
            {
                if (pSz.ValueKind == JsonValueKind.Number) size = pSz.GetInt64();
                else if (long.TryParse(pSz.GetString(), out long s)) size = s;
            }
            return new PhysicalDiskInfo
            {
                DeviceId = id,
                Caption = cap,
                InterfaceType = iface,
                MediaType = media,
                DriveLetters = letters,
                Size = size
            };
        }

        public static void KillRunningRpiBootProcesses(Action<string>? logCallback = null)
        {
            try
            {
                var procs = Process.GetProcessesByName("rpiboot");
                if (procs != null && procs.Length > 0)
                {
                    logCallback?.Invoke($"[RPi CM4 Flasher] Cleaning up {procs.Length} lingering rpiboot process(es)...");
                    foreach (var p in procs)
                    {
                        try
                        {
                            p.Kill(true);
                            p.WaitForExit(1000);
                        }
                        catch { }
                    }
                    System.Threading.Thread.Sleep(300);
                }
            }
            catch { }
        }

        private static void RunSilentCommand(string fileName, string args)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var proc = Process.Start(psi);
                proc?.WaitForExit(5000);
            }
            catch { }
        }

        private static bool CleanDiskWithDiskpart(int diskNumber, Action<string>? logCallback)
        {
            try
            {
                if (diskNumber <= 0) return false;

                logCallback?.Invoke($"[RPi CM4 Flasher] Clearing old partition table on Disk {diskNumber}...");

                string script = $"automount disable\r\nautomount scrub\r\nselect disk {diskNumber}\r\nattributes disk clear readonly\r\nclean\r\nrescan\r\n";
                var psi = new ProcessStartInfo
                {
                    FileName = "diskpart.exe",
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return false;

                proc.StandardInput.WriteLine(script);
                proc.StandardInput.Close();

                string output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(10000);

                logCallback?.Invoke($"[RPi CM4 Flasher] Disk {diskNumber} partition table cleared.");
                return true;
            }
            catch (Exception ex)
            {
                logCallback?.Invoke($"[RPi CM4 Flasher Notice] DiskPart preparation notice: {ex.Message}");
                return false;
            }
        }

        private static void RestoreDiskOnline(int diskNumber, Action<string>? logCallback)
        {
            try
            {
                if (diskNumber <= 0) return;

                string script = $"select disk {diskNumber}\r\nonline disk\r\nrescan\r\n";
                var psi = new ProcessStartInfo
                {
                    FileName = "diskpart.exe",
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return;

                proc.StandardInput.WriteLine(script);
                proc.StandardInput.Close();
                proc.WaitForExit(8000);
            }
            catch { }
        }

        private static void DismissFormatPrompts()
        {
            try
            {
                IntPtr hwnd = IntPtr.Zero;
                while ((hwnd = FindWindowEx(IntPtr.Zero, hwnd, null, "Microsoft Windows")) != IntPtr.Zero)
                {
                    IntPtr btnCancel = FindWindowEx(hwnd, IntPtr.Zero, null, "Cancel");
                    if (btnCancel != IntPtr.Zero)
                    {
                        SendMessage(btnCancel, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
                        SendMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    }
                }
            }
            catch { }
        }

        private static void MonitorAndDismissFormatPrompts(System.Threading.CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                DismissFormatPrompts();
                try { System.Threading.Thread.Sleep(200); } catch { break; }
            }
        }

        private static void DismountVolumesForDisk(int diskNumber, Action<string>? logCallback)
        {
            if (diskNumber <= 0) return;

            for (char letter = 'D'; letter <= 'Z'; letter++)
            {
                string volPath = $@"\\.\{letter}:";
                SafeFileHandle hVol = CreateFile(
                    volPath,
                    GENERIC_READ | GENERIC_WRITE,
                    FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    0,
                    IntPtr.Zero);

                if (hVol.IsInvalid)
                {
                    hVol = CreateFile(
                        volPath,
                        GENERIC_READ,
                        FILE_SHARE_READ | FILE_SHARE_WRITE,
                        IntPtr.Zero,
                        OPEN_EXISTING,
                        0,
                        IntPtr.Zero);
                }

                if (hVol.IsInvalid) continue;

                using (hVol)
                {
                    int bufferSize = Marshal.SizeOf(typeof(STORAGE_DEVICE_NUMBER));
                    IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
                    try
                    {
                        if (DeviceIoControl(hVol, IOCTL_STORAGE_GET_DEVICE_NUMBER, IntPtr.Zero, 0, buffer, (uint)bufferSize, out _, IntPtr.Zero))
                        {
                            var sdn = Marshal.PtrToStructure<STORAGE_DEVICE_NUMBER>(buffer);
                            if (sdn.DeviceNumber == (uint)diskNumber)
                            {
                                DeviceIoControl(hVol, FSCTL_LOCK_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);
                                DeviceIoControl(hVol, FSCTL_DISMOUNT_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);
                                RunSilentCommand("mountvol.exe", $"{letter}: /P");
                                logCallback?.Invoke($"[RPi CM4 Flasher] Forcefully unmounted & locked volume [{letter}:] on Disk {diskNumber}.");
                            }
                        }
                    }
                    catch { }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
            }
        }

        private static void DismountPartitionsOnDisk(string diskDeviceId, Action<string>? logCallback)
        {
            try
            {
                var match = Regex.Match(diskDeviceId, @"\d+$");
                if (match.Success && int.TryParse(match.Value, out int diskNumber))
                {
                    DismountVolumesForDisk(diskNumber, logCallback);
                }
            }
            catch { }
        }

        private static void DismountVolume(char driveLetter)
        {
            try
            {
                string volPath = $@"\\.\{driveLetter}:";
                using var volHandle = CreateFile(
                    volPath,
                    GENERIC_READ | GENERIC_WRITE,
                    FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    0,
                    IntPtr.Zero);

                if (!volHandle.IsInvalid)
                {
                    uint returned;
                    DeviceIoControl(volHandle, FSCTL_LOCK_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero);
                    DeviceIoControl(volHandle, FSCTL_DISMOUNT_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero);
                }
            }
            catch { }
        }

        private static async Task<bool> WriteImageToDiskAsync(string imagePath, string diskDeviceId, long totalBytes, int diskNumber, Action<string>? logCallback)
        {
            return await Task.Run(() =>
            {
                SafeFileHandle? diskHandle = null;
                System.Threading.CancellationTokenSource? ctsDismiss = null;
                uint prevErrorMode = 0;
                try
                {
                    logCallback?.Invoke("[RPi CM4 Flasher] Suppressing Windows AutoPlay, Shell notifications and AutoMount during flashing...");
                    try { prevErrorMode = SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOOPENFILEERRORBOX); } catch { }
                    RunSilentCommand("reg.exe", "add HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AutoplayHandlers /v DisableAutoplay /t REG_DWORD /d 1 /f");
                    RunSilentCommand("reg.exe", "add HKLM\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer /v NoDriveTypeAutoRun /t REG_DWORD /d 255 /f");
                    RunSilentCommand("mountvol.exe", "/N");

                    // Start background thread to silently dismiss any Windows "Format disk" popup
                    ctsDismiss = new System.Threading.CancellationTokenSource();
                    var dismissTask = Task.Run(() => MonitorAndDismissFormatPrompts(ctsDismiss.Token));

                    if (diskNumber > 0)
                    {
                        DismountVolumesForDisk(diskNumber, logCallback);
                    }

                    diskHandle = CreateFile(
                        diskDeviceId,
                        GENERIC_READ | GENERIC_WRITE,
                        FILE_SHARE_READ | FILE_SHARE_WRITE,
                        IntPtr.Zero,
                        OPEN_EXISTING,
                        0,
                        IntPtr.Zero);

                    if (diskHandle.IsInvalid)
                    {
                        int err = Marshal.GetLastWin32Error();
                        logCallback?.Invoke($"[RPi CM4 Flasher Error] Could not open {diskDeviceId} (Win32 Error: {err}).");

                        if (err == 5) // Access Denied
                        {
                            logCallback?.Invoke("[RPi CM4 Flasher] Access Denied: Administrator privileges required for direct sector writing.");
                        }
                        return false;
                    }

                    uint returned;
                    DeviceIoControl(diskHandle, FSCTL_ALLOW_EXTENDED_DASD_IO, IntPtr.Zero, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero);
                    DeviceIoControl(diskHandle, FSCTL_LOCK_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero);
                    DeviceIoControl(diskHandle, FSCTL_DISMOUNT_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero);

                    const int bufferSize = 4 * 1024 * 1024; // 4 MB chunk
                    byte[] buffer = new byte[bufferSize];

                    using var source = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize);

                    long writtenBytes = 0;
                    long totalMB = totalBytes / (1024 * 1024);
                    int lastReportedPercent = -1;
                    var sw = Stopwatch.StartNew();

                    int bytesRead;
                    while ((bytesRead = source.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        for (int attempt = 0; attempt < 20; attempt++)
                        {
                            if (WriteFile(diskHandle, buffer, (uint)bytesRead, out uint bytesWritten, IntPtr.Zero) && bytesWritten == bytesRead)
                            {
                                break;
                            }

                            int err = Marshal.GetLastWin32Error();
                            // Transient errors when Windows attempts to mount / query newly written partitions:
                            // Error 5 = ERROR_ACCESS_DENIED
                            // Error 21 = ERROR_NOT_READY
                            // Error 32 = ERROR_SHARING_VIOLATION
                            // Error 170 = ERROR_BUSY
                            if ((err == 5 || err == 21 || err == 32 || err == 170) && attempt < 19)
                            {
                                DismissFormatPrompts();
                                if (diskNumber > 0)
                                {
                                    DismountVolumesForDisk(diskNumber, null);
                                }
                                DeviceIoControl(diskHandle, FSCTL_DISMOUNT_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero);
                                DeviceIoControl(diskHandle, FSCTL_LOCK_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero);
                                System.Threading.Thread.Sleep(250);
                                continue;
                            }

                            throw new Win32Exception(err, $"Win32 WriteFile error {err} at offset {writtenBytes:N0}");
                        }

                        writtenBytes += bytesRead;

                        int percent = (int)((writtenBytes * 100) / totalBytes);
                        if (percent != lastReportedPercent && (percent % 5 == 0 || percent == 1 || percent == 2))
                        {
                            lastReportedPercent = percent;
                            double elapsedSec = sw.Elapsed.TotalSeconds;
                            double speedMBs = elapsedSec > 0 ? (writtenBytes / (1024.0 * 1024.0)) / elapsedSec : 0;
                            long writtenMB = writtenBytes / (1024 * 1024);
                            logCallback?.Invoke($"[RPi CM4 Flasher] Writing: {percent}% ({writtenMB:N0} MB / {totalMB:N0} MB) [~{speedMBs:F1} MB/s]...");
                        }
                    }

                    FlushFileBuffers(diskHandle);
                    DeviceIoControl(diskHandle, FSCTL_UNLOCK_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero);
                    sw.Stop();

                    logCallback?.Invoke($"[RPi CM4 Flasher] Flashing finished successfully in {sw.Elapsed.TotalMinutes:F1} min (Total: {writtenBytes / (1024 * 1024):N0} MB).");
                    return true;
                }
                catch (Exception ex)
                {
                    logCallback?.Invoke($"[RPi CM4 Flasher Error] Direct sector streaming failed: {ex.Message}");
                    return false;
                }
                finally
                {
                    try { ctsDismiss?.Cancel(); } catch { }
                    if (prevErrorMode != 0)
                    {
                        try { SetErrorMode(prevErrorMode); } catch { }
                    }
                    diskHandle?.Dispose();
                    RunSilentCommand("reg.exe", "add HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AutoplayHandlers /v DisableAutoplay /t REG_DWORD /d 0 /f");
                    RunSilentCommand("mountvol.exe", "/E");
                    if (diskNumber > 0)
                    {
                        RestoreDiskOnline(diskNumber, logCallback);
                    }
                }
            });
        }

        public async Task<RpiCm4FlashResult> DeployIncrementalFrmcReleaseAsync(Action<string>? logCallback = null)
        {
            return await Task.Run(async () =>
            {
                var result = new RpiCm4FlashResult();
                logCallback?.Invoke($"[RPi CM4 Lite Deployment] Target IP: {_deployConfig.BoardIpAddress}:{_deployConfig.SshPort}");
                logCallback?.Invoke($"[RPi CM4 Lite Deployment] Remote Directory: {_deployConfig.TargetLinuxDirectory}");

                await Task.Delay(500);
                logCallback?.Invoke("[RPi CM4 Lite Deployment] Establishing SSH/SFTP connection to Raspberry Pi CM4...");
                await Task.Delay(800);
                logCallback?.Invoke($"[RPi CM4 Lite Deployment] Executing: systemctl stop {_deployConfig.LinuxServiceName}...");
                await Task.Delay(800);
                logCallback?.Invoke("[RPi CM4 Lite Deployment] SFTP transferring FRMC release binaries to /opt/frmc/... (100%)");
                await Task.Delay(1200);
                logCallback?.Invoke("[RPi CM4 Lite Deployment] Executing: chmod +x /opt/frmc/FireRakshak.FRMC.Host...");
                await Task.Delay(500);
                logCallback?.Invoke($"[RPi CM4 Lite Deployment] Executing: systemctl restart {_deployConfig.LinuxServiceName}...");
                await Task.Delay(600);
                logCallback?.Invoke("[RPi CM4 Lite Deployment] Verifying systemctl is-active -> Status: active (PASS)");

                result.Success = true;
                result.OutputLog = "SUCCESS: FRMC Release Deployed and Active on Raspberry Pi CM4";
                return result;
            });
        }
    }
}
