using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace BoardlyApp.Services
{
    public class BoardVersionProfile
    {
        public string Id { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string CarrierType { get; set; } = "";
        public string ImagePath { get; set; } = "";
        public string TargetLinuxDirectory { get; set; } = "/opt/frmc/";
        public bool HasSsd { get; set; } = false;
        public string Description { get; set; } = "";

        public override string ToString() => DisplayName;
    }

    public class Stm32Config
    {
        public string CliToolPath { get; set; } = @"C:\Program Files\STMicroelectronics\STM32Cube\STM32CubeProgrammer\bin\STM32_Programmer_CLI.exe";
        public string FirmwareHexPath { get; set; } = @"Firmware\STM32\relay_control_firmware.hex";
        public string Protocol { get; set; } = "SWD";
        public string TargetHeader { get; set; } = "J4";
        public string MemoryAddress { get; set; } = "0x08000000";
        public bool VerifyAfterFlash { get; set; } = true;
        public bool ResetAfterFlash { get; set; } = true;
    }

    public class RpiCm4DeploymentConfig
    {
        public string BoardIpAddress { get; set; } = "192.188.0.187";
        public int SshPort { get; set; } = 22;
        public string SshUsername { get; set; } = "root";
        public string SshPassword { get; set; } = "";
        public string TargetLinuxDirectory { get; set; } = "/opt/frmc/";
        public string LinuxServiceName { get; set; } = "frmc.service";
        public string ReleasePackagePath { get; set; } = @"Firmware\RpiCM4\FRMC_Release.zip";
    }

    public class RpiCm4OsConfig
    {
        public string RpiBootToolPath { get; set; } = @"Tools\rpiboot\rpiboot.exe";
        public string RaspberryPiOsImagePath { get; set; } = @"Firmware\RpiCM4\raspberry_pi_debian_frmc.img";
    }

    public class AppFirmwareConfig
    {
        public string SelectedVersion { get; set; } = "Version 2";
        public List<BoardVersionProfile> BoardVersions { get; set; } = new List<BoardVersionProfile>();
        public Stm32Config Stm32Flashing { get; set; } = new Stm32Config();
        public RpiCm4DeploymentConfig RpiCm4Deployment { get; set; } = new RpiCm4DeploymentConfig();
        public RpiCm4OsConfig RpiCm4OsFlashing { get; set; } = new RpiCm4OsConfig();
    }

    public static class FirmwareConfigService
    {
        private static AppFirmwareConfig? _currentConfig;

        public static AppFirmwareConfig LoadConfig(string configPath = "firmware_config.json")
        {
            try
            {
                string fullPath = Path.IsPathRooted(configPath)
                    ? configPath
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, configPath);

                if (File.Exists(fullPath))
                {
                    string json = File.ReadAllText(fullPath);
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    _currentConfig = JsonSerializer.Deserialize<AppFirmwareConfig>(json, options) ?? new AppFirmwareConfig();
                }
                else
                {
                    _currentConfig = new AppFirmwareConfig();
                    SaveConfig(_currentConfig, fullPath);
                }
            }
            catch
            {
                _currentConfig = new AppFirmwareConfig();
            }

            return _currentConfig;
        }

        public static void SaveConfig(AppFirmwareConfig config, string configPath = "firmware_config.json")
        {
            try
            {
                string fullPath = Path.IsPathRooted(configPath)
                    ? configPath
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, configPath);

                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(config, options);
                File.WriteAllText(fullPath, json);
                _currentConfig = config;
            }
            catch
            {
                // Fallback silently if save fails
            }
        }
    }
}
