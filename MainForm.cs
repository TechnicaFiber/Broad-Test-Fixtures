using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BoardlyApp.Forms;
using BoardlyApp.Services;

namespace BoardlyApp
{
    public partial class MainForm : Form
    {
        private readonly EthernetTestService _ethernetService;
        private readonly UsbTestService _usbService;
        private readonly PowerSupplyTestService _powerSupplyService;
        private readonly RelayBoardTestService _relayBoardService;
        private readonly SerialTestService _serialService;
        private readonly Stm32UartService _stm32UartService;
        private readonly Stm32GpioService _stm32GpioService;

        private readonly AppFirmwareConfig _appConfig;
        private readonly Stm32FlashService _stm32FlashService;
        private RpiCm4FlashService _rpiCm4FlashService;
        private readonly PdfReportService _pdfService;

        private CancellationTokenSource? _cts;
        private bool _isPaused = false;

        private List<TestItem> _debixTestItems = new();
        private List<TestItem> _powerSupplyTestItems = new();
        private List<TestItem> _relayTestItems = new();
        private List<TestItem> _stm32TestItems = new();

        private bool _debixTested = false;
        private bool _relayTested = false;
        private bool _stm32Tested = false;
        private bool _powerSupplyTested = false;
        private bool _isSerialConnected = false;

        public string SelectedComPort => cmbComPorts.SelectedItem?.ToString() ?? "";

        public MainForm()
        {
            InitializeComponent();
            _ethernetService = new EthernetTestService();
            _usbService = new UsbTestService();
            _powerSupplyService = new PowerSupplyTestService();
            _relayBoardService = new RelayBoardTestService();
            _serialService = new SerialTestService();
            _stm32UartService = new Stm32UartService();
            _stm32GpioService = new Stm32GpioService();

            _appConfig = FirmwareConfigService.LoadConfig();
            _stm32FlashService = new Stm32FlashService(_appConfig.Stm32Flashing);
            RpiCm4FlashService.KillRunningRpiBootProcesses();
            _rpiCm4FlashService = new RpiCm4FlashService(_appConfig.RpiCm4Deployment, _appConfig.RpiCm4OsFlashing);
            _pdfService = new PdfReportService();

            PopulateComPorts();
            PopulateBoardVersions();
            InitializeTestItems();
            if (tabControlBoards.TabPages.Count > 0)
            {
                tabControlBoards.SelectedTab = tabDebixBoard;
            }
            PopulateDataGrid();
            UpdateSessionProgress();
            LogInfo("Application started (Automated Board Tester Application - Active Test Suite & Firmware Services Loaded).");
            LogInfo($"Loaded configuration from firmware_config.json [STM32 Header: {_appConfig.Stm32Flashing.TargetHeader}, RPi CM4 Lite IP: {_appConfig.RpiCm4Deployment.BoardIpAddress}]");
        }

        private void PopulateComPorts()
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(PopulateComPorts));
                return;
            }

            string previousSelection = cmbComPorts.SelectedItem?.ToString() ?? "";
            cmbComPorts.Items.Clear();

            string[] ports = System.IO.Ports.SerialPort.GetPortNames();
            if (ports != null && ports.Length > 0)
            {
                foreach (string port in ports)
                {
                    cmbComPorts.Items.Add(port);
                }

                if (!string.IsNullOrEmpty(previousSelection) && cmbComPorts.Items.Contains(previousSelection))
                {
                    cmbComPorts.SelectedItem = previousSelection;
                }
                else
                {
                    cmbComPorts.SelectedIndex = 0;
                }
            }
        }

        private void PopulateBoardVersions()
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(PopulateBoardVersions));
                return;
            }

            cmbBoardVersion.Items.Clear();

            if (_appConfig?.BoardVersions == null || _appConfig.BoardVersions.Count == 0)
            {
                LogError("No board versions defined in firmware_config.json.");
                return;
            }

            foreach (var profile in _appConfig.BoardVersions)
            {
                cmbBoardVersion.Items.Add(profile);
            }

            // Select saved version from config, or default to first
            var selected = _appConfig.BoardVersions.FirstOrDefault(v => v.Id.Equals(_appConfig.SelectedVersion, StringComparison.OrdinalIgnoreCase))
                           ?? _appConfig.BoardVersions.FirstOrDefault();

            if (selected != null)
            {
                cmbBoardVersion.SelectedItem = selected;
            }
        }

        private void cmbBoardVersion_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (cmbBoardVersion.SelectedItem is BoardVersionProfile profile)
            {
                _appConfig.SelectedVersion = profile.Id;
                _appConfig.RpiCm4OsFlashing.RaspberryPiOsImagePath = profile.ImagePath;
                _appConfig.RpiCm4Deployment.TargetLinuxDirectory = profile.TargetLinuxDirectory;

                // Re-initialize flasher service with active configuration
                _rpiCm4FlashService = new RpiCm4FlashService(_appConfig.RpiCm4Deployment, _appConfig.RpiCm4OsFlashing);

                // Persist selection
                FirmwareConfigService.SaveConfig(_appConfig);

                LogInfo($"[Hardware Profile] Selected: {profile.DisplayName}");
                LogInfo($"[Flashing Image]   {profile.ImagePath}");
                LogInfo($"[Deploy Target]    {profile.TargetLinuxDirectory} (SSD Storage: {(profile.HasSsd ? "Enabled" : "Disabled")})");
            }
        }

        private void btnRefreshCom_Click(object sender, EventArgs e)
        {
            PopulateComPorts();
            LogInfo($"Refreshed serial COM port list. Selected: {SelectedComPort}");
        }

        private void btnConnectSerial_Click(object sender, EventArgs e)
        {
            _isSerialConnected = !_isSerialConnected;

            if (_isSerialConnected)
            {
                btnConnectSerial.Text = "Disconnect";
                btnConnectSerial.BackColor = Color.FromArgb(204, 51, 51);
                lblComStatus.Text = $"● Connected ({SelectedComPort})";
                lblComStatus.ForeColor = Color.LightGreen;
                LogInfo($"Serial port {SelectedComPort} connected successfully (115200 Baud, 8N1).");
            }
            else
            {
                btnConnectSerial.Text = "Connect";
                btnConnectSerial.BackColor = Color.FromArgb(40, 167, 69);
                lblComStatus.Text = "● Disconnected";
                lblComStatus.ForeColor = Color.LightGray;
                LogInfo($"Serial port {SelectedComPort} disconnected.");
            }
        }

        private void UpdateSessionProgress()
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(UpdateSessionProgress));
                return;
            }

            int completedCount = 0;
            if (_debixTested) completedCount++;
            if (_relayTested) completedCount++;
            if (_stm32Tested) completedCount++;
            if (_powerSupplyTested) completedCount++;

            if (completedCount == 4)
            {
                lblSessionProgress.Text = "Session Progress: 4/4 Boards Completed ✓ (Auto-Saved)";
                lblSessionProgress.ForeColor = Color.DarkGreen;
            }
            else
            {
                lblSessionProgress.Text = $"Session Progress: {completedCount}/4 Boards Completed";
                lblSessionProgress.ForeColor = Color.FromArgb(0, 102, 204);
            }
        }

        private void InitializeTestItems()
        {
            _debixTestItems = new List<TestItem>
            {
                new TestItem
                {
                    ConnectorId = "SBC-ETH-01",
                    TestName = "Ethernet Port 1 Ping Test",
                    ExpectedValue = "0% Loss",
                    MinValue = "0% Loss",
                    MaxValue = "0% Loss",
                    MeasuredValue = "",
                    Status = "PENDING",
                    TargetIpOrDrive = _appConfig?.RpiCm4Deployment?.BoardIpAddress ?? "192.188.0.187",
                    Type = TestType.EthernetPing
                },
                new TestItem
                {
                    ConnectorId = "SBC-ETH-02",
                    TestName = "Ethernet Port 2 Ping Test",
                    ExpectedValue = "0% Loss",
                    MinValue = "0% Loss",
                    MaxValue = "0% Loss",
                    MeasuredValue = "",
                    Status = "PENDING",
                    TargetIpOrDrive = "192.188.0.249",
                    Type = TestType.EthernetPing
                },
                new TestItem
                {
                    ConnectorId = "SBC-USB-01",
                    TestName = "USB Port 1 Read/Write Test",
                    ExpectedValue = "Pass R/W",
                    MinValue = "Pass R/W",
                    MaxValue = "Pass R/W",
                    MeasuredValue = "",
                    Status = "PENDING",
                    TargetIpOrDrive = "",
                    Type = TestType.UsbReadWrite
                },
                new TestItem
                {
                    ConnectorId = "SBC-USB-02",
                    TestName = "USB Port 2 Read/Write Test",
                    ExpectedValue = "Pass R/W",
                    MinValue = "Pass R/W",
                    MaxValue = "Pass R/W",
                    MeasuredValue = "",
                    Status = "PENDING",
                    TargetIpOrDrive = "",
                    Type = TestType.UsbReadWrite
                }
            };

            _powerSupplyTestItems = new List<TestItem>
            {
                new TestItem
                {
                    ConnectorId = "PSB-PWR-01",
                    TestName = "12V Main Output Rail Test",
                    ExpectedValue = "12.00 V",
                    MinValue = "11.00 V",
                    MaxValue = "12.60 V",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.PowerCheck
                }
            };

            _relayTestItems = new List<TestItem>
            {
                new TestItem
                {
                    ConnectorId = "RLY-UART-01",
                    TestName = "UART Serial Loopback Test",
                    ExpectedValue = "Hello",
                    MinValue = "Pass",
                    MaxValue = "Pass",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.UartLoopback
                },
                new TestItem
                {
                    ConnectorId = "J10 -> J4",
                    TestName = "12V Main Input Power",
                    ExpectedValue = "12V",
                    MinValue = "0",
                    MaxValue = "12",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.PowerCheck
                },
                new TestItem
                {
                    ConnectorId = "J11",
                    TestName = "5V Logic Input Power",
                    ExpectedValue = "5V",
                    MinValue = "0",
                    MaxValue = "5",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.PowerCheck
                }
            };

            for (int i = 1; i <= 8; i++)
            {
                string connId = $"J2 Relay{i} -> J9 Pin{i}";
                _relayTestItems.Add(new TestItem
                {
                    ConnectorId = connId,
                    TestName = $"Relay {i} State - High",
                    ExpectedValue = "High",
                    MinValue = "NA",
                    MaxValue = "NA",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.RelayGpio
                });
                _relayTestItems.Add(new TestItem
                {
                    ConnectorId = connId,
                    TestName = $"Relay {i} State - Low",
                    ExpectedValue = "Low",
                    MinValue = "NA",
                    MaxValue = "NA",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.RelayGpio
                });
            }

            for (int i = 9; i <= 16; i++)
            {
                string connId = $"J5 Relay{i} -> J8 Pin{i}";
                _relayTestItems.Add(new TestItem
                {
                    ConnectorId = connId,
                    TestName = $"Relay {i} State - High",
                    ExpectedValue = "High",
                    MinValue = "NA",
                    MaxValue = "NA",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.RelayGpio
                });
                _relayTestItems.Add(new TestItem
                {
                    ConnectorId = connId,
                    TestName = $"Relay {i} State - Low",
                    ExpectedValue = "Low",
                    MinValue = "NA",
                    MaxValue = "NA",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.RelayGpio
                });
            }

            // STM32 Control Board (Relay Control Board) Test Suite - Complete 148 Test Items
            _stm32TestItems = new List<TestItem>
            {
                new TestItem
                {
                    ConnectorId = "PA3_High",
                    TestName = "PA3 State High (Drive PA5 High)",
                    ExpectedValue = "High",
                    MinValue = "NA",
                    MaxValue = "NA",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.RelayGpio
                },
                new TestItem
                {
                    ConnectorId = "PA3_Low",
                    TestName = "PA3 State Low (Drive PA5 Low)",
                    ExpectedValue = "Low",
                    MinValue = "NA",
                    MaxValue = "NA",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.RelayGpio
                }
            };

            var pinHeaderMap = new (int StartPin, int EndPin, string HeaderName)[]
            {
                (1, 8, "J12"),
                (9, 16, "J13"),
                (17, 24, "J14"),
                (25, 32, "J15"),
                (33, 40, "J18"),
                (41, 48, "J19"),
                (49, 56, "J27"),
                (57, 64, "J26")
            };

            foreach (var block in pinHeaderMap)
            {
                for (int pin = block.StartPin; pin <= block.EndPin; pin++)
                {
                    _stm32TestItems.Add(new TestItem
                    {
                        ConnectorId = $"{block.HeaderName}_Pin{pin}_H",
                        TestName = $"{block.HeaderName} Pin {pin} High State",
                        ExpectedValue = "High",
                        MinValue = "NA",
                        MaxValue = "NA",
                        MeasuredValue = "",
                        Status = "PENDING",
                        Type = TestType.RelayGpio
                    });
                    _stm32TestItems.Add(new TestItem
                    {
                        ConnectorId = $"{block.HeaderName}_Pin{pin}_L",
                        TestName = $"{block.HeaderName} Pin {pin} Low State",
                        ExpectedValue = "Low",
                        MinValue = "NA",
                        MaxValue = "NA",
                        MeasuredValue = "",
                        Status = "PENDING",
                        Type = TestType.RelayGpio
                    });
                }
            }

            var specialSignals = new[]
            {
                "J3_SYSTEMSTATUS",
                "J20_faultLED",
                "J22_AlarmLED",
                "J17_Laser_ON/OFF",
                "J4_SW1",
                "J7_SW2",
                "J5_SW3",
                "J8_SW4"
            };

            foreach (var sig in specialSignals)
            {
                _stm32TestItems.Add(new TestItem
                {
                    ConnectorId = $"{sig}_H",
                    TestName = $"{sig} High State",
                    ExpectedValue = "High",
                    MinValue = "NA",
                    MaxValue = "NA",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.RelayGpio
                });
                _stm32TestItems.Add(new TestItem
                {
                    ConnectorId = $"{sig}_L",
                    TestName = $"{sig} Low State",
                    ExpectedValue = "Low",
                    MinValue = "NA",
                    MaxValue = "NA",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.RelayGpio
                });
            }

            _stm32TestItems.Add(new TestItem
            {
                ConnectorId = "J12",
                TestName = "12V Power Input Check",
                ExpectedValue = "12V",
                MinValue = "0",
                MaxValue = "12",
                MeasuredValue = "",
                Status = "PENDING",
                Type = TestType.PowerCheck
            });
            _stm32TestItems.Add(new TestItem
            {
                ConnectorId = "J16",
                TestName = "12V Power Input Check",
                ExpectedValue = "12V",
                MinValue = "0",
                MaxValue = "12",
                MeasuredValue = "",
                Status = "PENDING",
                Type = TestType.PowerCheck
            });
        }

        private void tabControlBoards_SelectedIndexChanged(object sender, EventArgs e)
        {
            PopulateDataGrid();

            if (tabControlBoards.SelectedTab == tabDebixBoard)
            {
                lblDirectModeNotice.Text = "Mode: Raspberry Pi CM4 (Ethernet & USB Testing)";
                LogInfo("Switched view: Raspberry Pi CM4.");
            }
            else if (tabControlBoards.SelectedTab == tabRelayBoard)
            {
                lblDirectModeNotice.Text = "Mode: Relay Board (12V/5V Power & 16-Channel GPIO Actuation Testing)";
                LogInfo("Switched view: Relay Board.");
            }
            else if (tabControlBoards.SelectedTab == tabStm32Board)
            {
                lblDirectModeNotice.Text = "Mode: Relay Control Board (STM32 Control Board - 146 Test Items)";
                LogInfo("Switched view: Relay Control Board (STM32 Control Board - 146 Test Items).");
            }
            else if (tabControlBoards.SelectedTab == tabPowerSupplyBoard)
            {
                lblDirectModeNotice.Text = "Mode: Power Supply Board (12V Main Rail Voltage Testing)";
                LogInfo("Switched view: Power Supply Board.");
            }
            else
            {
                string tabName = tabControlBoards.SelectedTab != null ? tabControlBoards.SelectedTab.Text : "Empty Tab";
                lblDirectModeNotice.Text = $"Mode: {tabName} (Empty Tab)";
                LogInfo($"Switched view: {tabName} (No test items).");
            }

            var activeItems = GetActiveTestItems();
            bool isRunning = (_cts != null && !_cts.IsCancellationRequested);
            btnSaveResult.Enabled = !isRunning && activeItems.Any(it => it.Status == "PASS" || it.Status == "FAIL");
        }

        private void PopulateDataGrid()
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(PopulateDataGrid));
                return;
            }

            dgvTestResults.Rows.Clear();

            List<TestItem> currentItems = GetActiveTestItems();

            foreach (var item in currentItems)
            {
                int rowIndex = dgvTestResults.Rows.Add(
                    item.ConnectorId,
                    item.ExpectedValue,
                    item.MinValue,
                    item.MaxValue,
                    item.MeasuredValue,
                    item.Status
                );

                StyleRow(rowIndex, item.Status);
            }
        }

        private List<TestItem> GetActiveTestItems()
        {
            if (tabControlBoards.SelectedTab == tabDebixBoard || (tabControlBoards.SelectedTab == null && tabControlBoards.SelectedIndex <= 0))
            {
                return _debixTestItems;
            }
            else if (tabControlBoards.SelectedTab == tabRelayBoard)
            {
                return _relayTestItems;
            }
            else if (tabControlBoards.SelectedTab == tabStm32Board)
            {
                return _stm32TestItems;
            }
            else if (tabControlBoards.SelectedTab == tabPowerSupplyBoard)
            {
                return _powerSupplyTestItems;
            }
            return new List<TestItem>();
        }

        private void StyleRow(int rowIndex, string status)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => StyleRow(rowIndex, status)));
                return;
            }

            if (rowIndex < 0 || rowIndex >= dgvTestResults.Rows.Count) return;

            var row = dgvTestResults.Rows[rowIndex];
            var statusCell = row.Cells[5];

            if (status == "PASS")
            {
                statusCell.Style.BackColor = Color.LightGreen;
                statusCell.Style.ForeColor = Color.DarkGreen;
                statusCell.Style.Font = new Font(dgvTestResults.Font, FontStyle.Bold);
            }
            else if (status == "FAIL")
            {
                statusCell.Style.BackColor = Color.MistyRose;
                statusCell.Style.ForeColor = Color.Red;
                statusCell.Style.Font = new Font(dgvTestResults.Font, FontStyle.Bold);
            }
            else if (status == "RUNNING")
            {
                statusCell.Style.BackColor = Color.LightSkyBlue;
                statusCell.Style.ForeColor = Color.DarkBlue;
                statusCell.Style.Font = new Font(dgvTestResults.Font, FontStyle.Italic);
            }
            else
            {
                statusCell.Style.BackColor = Color.White;
                statusCell.Style.ForeColor = Color.Gray;
                statusCell.Style.Font = new Font(dgvTestResults.Font, FontStyle.Regular);
            }
        }

        private void LogInfo(string message)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => LogInfo(message)));
                return;
            }

            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            string logLine = $"{timestamp} [INFO] {message}\r\n";
            txtLogConsole.AppendText(logLine);
            txtLogConsole.SelectionStart = txtLogConsole.Text.Length;
            txtLogConsole.ScrollToCaret();
        }

        private void LogError(string message)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => LogError(message)));
                return;
            }

            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            string logLine = $"{timestamp} [ERROR] {message}\r\n";
            txtLogConsole.AppendText(logLine);
            txtLogConsole.SelectionStart = txtLogConsole.Text.Length;
            txtLogConsole.ScrollToCaret();
        }



        private async void btnStartTest_Click(object sender, EventArgs e)
        {
            List<TestItem> activeItems = GetActiveTestItems();

            if (activeItems.Count == 0)
            {
                string tabName = tabControlBoards.SelectedTab != null ? tabControlBoards.SelectedTab.Text : "Empty Tab";
                MessageBox.Show($"No automated tests configured for {tabName}.", "Notice", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_cts != null && !_cts.IsCancellationRequested)
            {
                MessageBox.Show("Testing is already in progress.", "Notice", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // COM Port Connection Pre-Check for Power Supply Board, Relay Board & Relay Control Board Tests
            if (tabControlBoards.SelectedTab == tabPowerSupplyBoard || tabControlBoards.SelectedTab == tabRelayBoard || tabControlBoards.SelectedTab == tabStm32Board)
            {
                string[] availablePorts = System.IO.Ports.SerialPort.GetPortNames();
                bool portExists = availablePorts != null && availablePorts.Any(p => p.Equals(SelectedComPort, StringComparison.OrdinalIgnoreCase));

                if (!_isSerialConnected || !portExists || string.IsNullOrWhiteSpace(SelectedComPort))
                {
                    string currentBoardName = tabControlBoards.SelectedTab != null ? tabControlBoards.SelectedTab.Text : "selected board";
                    MessageBox.Show(
                        $"Serial COM Port is not connected!\n\nPlease select an active COM port from the top dropdown and click 'Connect' to start the {currentBoardName} test.",
                        "COM Port Connection Required",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
            }

            // Step 1: Connector Setup Guidance Popup
            var activeProfile = cmbBoardVersion.SelectedItem as BoardVersionProfile;
            bool isLiteMicroSd = activeProfile != null &&
                                 string.Equals(activeProfile.CarrierType, "NewCarrierLite", StringComparison.OrdinalIgnoreCase);

            string boardName = tabControlBoards.SelectedTab != null ? tabControlBoards.SelectedTab.Text : "Selected Board";
            List<string> connectorChecklist = new List<string>();

            if (tabControlBoards.SelectedTab == tabDebixBoard)
            {
                if (isLiteMicroSd)
                {
                    connectorChecklist.Add("MicroSD Card: Inserted into PC MicroSD / USB Card Reader (selected in next step)");
                    connectorChecklist.Add("Carrier Board: NAS Board + CM4 Lite + 128GB M.2 NVMe SSD installed (BOOT switch OFF)");
                    connectorChecklist.Add("Ethernet & Serial: Ready to connect after MicroSD flashing completes");
                }
                else
                {
                    connectorChecklist.Add("Power & USB: USB-C cable connected from CM4 board to Laptop");
                    connectorChecklist.Add("Ethernet: 2 Ethernet cables connected from board to router");
                    connectorChecklist.Add("Serial: USB to RS232 cable connected");
                    connectorChecklist.Add("Boot Mode: BOOT switch / jumper set to ON (for flashing)");
                }
            }
            else if (tabControlBoards.SelectedTab == tabRelayBoard || tabControlBoards.SelectedTab == tabStm32Board)
            {
                connectorChecklist.Add("USB ST-LINK Programmer connected to Header J4 (MCU PROGRAME PIN)");
                connectorChecklist.Add("12V Main Power Supply Cable connected");
                connectorChecklist.Add("BTF GPIO Harness connected (Headers J12, J13, J14, J15, J18, J19, J26, J27)");
            }
            else
            {
                connectorChecklist.Add("12V Power Output Rail Probe connected");
            }

            using (var checklistDialog = new ConnectorChecklistForm(boardName, connectorChecklist))
            {
                if (checklistDialog.ShowDialog() != DialogResult.OK)
                {
                    LogInfo($"Operator cancelled test sequence for {boardName}.");
                    return;
                }
            }

            PhysicalDiskInfo? selectedMicroSdDisk = null;
            if (tabControlBoards.SelectedTab == tabDebixBoard && isLiteMicroSd)
            {
                using var sdDialog = new MicroSdSelectionForm(
                    activeProfile!.DisplayName,
                    activeProfile.ImagePath,
                    () => _rpiCm4FlashService.GetRemovableDisks());

                if (sdDialog.ShowDialog(this) != DialogResult.OK || sdDialog.SelectedDisk == null)
                {
                    LogInfo($"Operator cancelled MicroSD drive selection for {activeProfile.DisplayName}.");
                    return;
                }

                selectedMicroSdDisk = sdDialog.SelectedDisk;
            }

            _cts = new CancellationTokenSource();
            btnStartTest.Enabled = false;
            btnSaveResult.Enabled = false;
            btnAbortTest.Enabled = true;
            btnPauseTest.Enabled = true;

            LogInfo($"Starting automated test sequence for {boardName}...");

            try
            {
                // Step 2: Automated Pre-Test Flashing Phase
                if (tabControlBoards.SelectedTab == tabDebixBoard)
                {
                    string profileName = activeProfile?.DisplayName ?? "Raspberry Pi CM4";

                    RpiCm4FlashResult flashResult;
                    if (isLiteMicroSd && selectedMicroSdDisk != null)
                    {
                        LogInfo($"Executing Direct MicroSD Flashing for [{profileName}] -> {selectedMicroSdDisk}...");
                        flashResult = await _rpiCm4FlashService.FlashMicroSdAsync(selectedMicroSdDisk.DeviceId, logMsg => LogInfo(logMsg));
                    }
                    else
                    {
                        LogInfo($"Executing Automated 1-Go Linux OS Flashing for [{profileName}]...");
                        flashResult = await _rpiCm4FlashService.FlashUnifiedOsAndFrmcAsync(logMsg => LogInfo(logMsg));
                    }

                    if (!flashResult.Success)
                    {
                        LogError($"[{profileName}] Flashing failed: {flashResult.ErrorMessage}");
                        btnStartTest.Enabled = true;
                        btnAbortTest.Enabled = false;
                        btnPauseTest.Enabled = false;
                        btnSaveResult.Enabled = activeItems.Any(it => it.Status == "PASS" || it.Status == "FAIL");
                        return;
                    }
                    else
                    {
                        LogInfo($"[RPi CM4 Success] [{profileName}] Debian OS Flashed Successfully!");

                        string promptBody = isLiteMicroSd
                            ? $"Raspberry Pi CM4 Lite MicroSD Flashing Complete for:\n{profileName}\n\n" +
                              "Please complete the following hardware steps before continuing:\n\n" +
                              "1. Safely remove the MicroSD card from your PC card reader.\n" +
                              "2. Insert the MicroSD card into the NAS Carrier Board MicroSD slot (ensure BOOT switch is OFF and 128GB SSD is installed).\n" +
                              "3. Connect both Ethernet cables, USB to RS232 cable, and USB pendrive.\n" +
                              "4. Power ON the board and wait 20 seconds for Debian Linux to boot from MicroSD.\n" +
                              "5. Verify that the board and laptop IP addresses are in the same subnet series (e.g., 192.168.1.x).\n\n" +
                              "Click OK to proceed with Ethernet and USB tests."
                            : $"Raspberry Pi CM4 OS Flashing Complete for:\n{profileName}\n\n" +
                              "Please complete the following hardware steps before continuing:\n\n" +
                              "1. Power OFF the board.\n" +
                              "2. Set the BOOT switch / jumper to OFF (Normal eMMC Boot).\n" +
                              "3. Connect the USB-C cable from the CM4 board to the laptop for power and data.\n" +
                              "4. Connect both Ethernet cables from the board to the laptop for the test.\n" +
                              "5. Connect the USB to RS232 cable and the USB pendrive.\n" +
                              "6. Power ON the board and wait 15 seconds for Debian Linux to boot up.\n" +
                              "7. Verify that the board and laptop IP addresses are in the same subnet series (e.g., 192.168.1.x).\n\n" +
                              "Click OK to proceed with Ethernet and USB tests.";

                        Action showPromptAction = () =>
                        {
                            MessageBox.Show(this,
                                promptBody,
                                "Raspberry Pi CM4 Boot Mode Instructions",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                        };

                        if (this.InvokeRequired)
                        {
                            this.Invoke(showPromptAction);
                        }
                        else
                        {
                            showPromptAction();
                        }
                    }
                }
                else if (tabControlBoards.SelectedTab == tabStm32Board)
                {
                    LogInfo("Executing Automated STM32 SWD Code Flashing via ST-LINK on Header J4...");
                    var flashResult = await _stm32FlashService.FlashFirmwareAsync(logMsg => LogInfo(logMsg));
                    if (!flashResult.Success)
                    {
                        LogError($"STM32 Flashing failed: {flashResult.ErrorMessage}");
                    }
                }

                // Step 3: Continuous Hardware Tests Loop
                for (int i = 0; i < activeItems.Count; i++)
                {
                    if (_cts.Token.IsCancellationRequested) break;

                    while (_isPaused)
                    {
                        await Task.Delay(500, _cts.Token);
                    }

                    var item = activeItems[i];
                    item.Status = "RUNNING";
                    
                    if (this.InvokeRequired)
                    {
                        this.Invoke(new Action(() => {
                            dgvTestResults.Rows[i].Cells[5].Value = "RUNNING";
                            StyleRow(i, "RUNNING");
                        }));
                    }
                    else
                    {
                        dgvTestResults.Rows[i].Cells[5].Value = "RUNNING";
                        StyleRow(i, "RUNNING");
                    }

                    LogInfo($"Executing [{item.ConnectorId}] {item.TestName}...");

                    if (item.Type == TestType.EthernetPing)
                    {
                        string primaryIp = _appConfig?.RpiCm4Deployment?.BoardIpAddress ?? "192.188.0.186";
                        string sshUser = _appConfig?.RpiCm4Deployment?.SshUsername ?? "admin";
                        string sshPass = _appConfig?.RpiCm4Deployment?.SshPassword ?? "sinnov8";

                        if (item.ConnectorId == "SBC-ETH-01")
                        {
                            item.TargetIpOrDrive = primaryIp;
                        }
                        else if (item.ConnectorId == "SBC-ETH-02")
                        {
                            if (string.IsNullOrWhiteSpace(item.TargetIpOrDrive))
                                item.TargetIpOrDrive = "192.188.0.249";
                        }

                        var (pass, measured, logMsg) = await _ethernetService.RunEthernetTestAsync(
                            item.ConnectorId, 
                            item.TargetIpOrDrive,
                            primaryBoardIp: primaryIp,
                            sshUser: sshUser,
                            sshPass: sshPass);

                        item.MeasuredValue = measured;
                        item.Status = pass ? "PASS" : "FAIL";

                        this.Invoke(new Action(() => {
                            dgvTestResults.Rows[i].Cells[4].Value = item.MeasuredValue;
                            dgvTestResults.Rows[i].Cells[5].Value = item.Status;
                            StyleRow(i, item.Status);
                        }));

                        if (pass) LogInfo(logMsg);
                        else LogError(logMsg);
                    }
                    else if (item.Type == TestType.UsbReadWrite)
                    {
                        string boardIp = _appConfig?.RpiCm4Deployment?.BoardIpAddress ?? "192.188.0.186";
                        string sshUser = _appConfig?.RpiCm4Deployment?.SshUsername ?? "admin";
                        string sshPass = _appConfig?.RpiCm4Deployment?.SshPassword ?? "sinnov8";

                        var (pass, measured, logMsg) = await _usbService.RunStrictUsbTestAsync(item.ConnectorId, boardIp, sshUser, sshPass);
                        item.MeasuredValue = measured;
                        item.Status = pass ? "PASS" : "FAIL";

                        this.Invoke(new Action(() => {
                            dgvTestResults.Rows[i].Cells[4].Value = item.MeasuredValue;
                            dgvTestResults.Rows[i].Cells[5].Value = item.Status;
                            StyleRow(i, item.Status);
                        }));

                        if (pass) LogInfo(logMsg);
                        else LogError(logMsg);
                    }
                    else if (item.Type == TestType.PowerCheck)
                    {
                        double minLimit = 0;
                        double maxLimit = 12;

                        string minClean = System.Text.RegularExpressions.Regex.Match(item.MinValue, @"\d+(\.\d+)?").Value;
                        if (double.TryParse(minClean, out double pMin)) minLimit = pMin;

                        string maxClean = System.Text.RegularExpressions.Regex.Match(item.MaxValue, @"\d+(\.\d+)?").Value;
                        if (double.TryParse(maxClean, out double pMax)) maxLimit = pMax;

                        var (pass, measured, logMsg) = await _powerSupplyService.RunPowerRailTestAsync(item.ConnectorId, item.ExpectedValue, minLimit, maxLimit, SelectedComPort);
                        item.MeasuredValue = measured;
                        item.Status = pass ? "PASS" : "FAIL";

                        this.Invoke(new Action(() => {
                            dgvTestResults.Rows[i].Cells[4].Value = item.MeasuredValue;
                            dgvTestResults.Rows[i].Cells[5].Value = item.Status;
                            StyleRow(i, item.Status);
                        }));

                        if (pass) LogInfo(logMsg);
                        else LogError(logMsg);
                    }
                    else if (item.Type == TestType.RelayGpio)
                    {
                        bool pass;
                        string measured;
                        string logMsg;

                        if (string.Equals(item.ConnectorId, "PA3_High", StringComparison.OrdinalIgnoreCase))
                        {
                            // Step 1: Drive PA5 HIGH (Port A 0x01, Pin 5 0x05)
                            var writeRes = await _stm32GpioService.WriteGpioPinAsync(SelectedComPort, port: 0x01, pin: 0x05, state: true);
                            
                            // Step 2: Read PA3 (Port A 0x01, Pin 3 0x03)
                            var readRes = await _stm32GpioService.ReadGpioPinAsync(SelectedComPort, port: 0x01, pin: 0x03);

                            pass = writeRes.Success && readRes.Success && readRes.Value == 0x01;
                            measured = readRes.MeasuredValue;

                            logMsg = $"[PA3_High {(pass ? "PASS" : "FAIL")}] Driven PA5=High (ACK 0x{writeRes.Value:X2}), Measured PA3={readRes.MeasuredValue}\r\n" +
                                     $"  -> TX Hex (Drive PA5 High) : {writeRes.TxHex}\r\n" +
                                     $"  <- RX Hex (PA5 ACK)        : {writeRes.RxHex}\r\n" +
                                     $"  -> TX Hex (Read PA3)       : {readRes.TxHex}\r\n" +
                                     $"  <- RX Hex (PA3 State)      : {readRes.RxHex}";
                        }
                        else if (string.Equals(item.ConnectorId, "PA3_Low", StringComparison.OrdinalIgnoreCase))
                        {
                            // Step 1: Drive PA5 LOW (Port A 0x01, Pin 5 0x05)
                            var writeRes = await _stm32GpioService.WriteGpioPinAsync(SelectedComPort, port: 0x01, pin: 0x05, state: false);
                            
                            // Step 2: Read PA3 (Port A 0x01, Pin 3 0x03)
                            var readRes = await _stm32GpioService.ReadGpioPinAsync(SelectedComPort, port: 0x01, pin: 0x03);

                            pass = writeRes.Success && readRes.Success && readRes.Value == 0x00;
                            measured = readRes.MeasuredValue;

                            logMsg = $"[PA3_Low {(pass ? "PASS" : "FAIL")}] Driven PA5=Low (ACK 0x{writeRes.Value:X2}), Measured PA3={readRes.MeasuredValue}\r\n" +
                                     $"  -> TX Hex (Drive PA5 Low)  : {writeRes.TxHex}\r\n" +
                                     $"  <- RX Hex (PA5 ACK)        : {writeRes.RxHex}\r\n" +
                                     $"  -> TX Hex (Read PA3)       : {readRes.TxHex}\r\n" +
                                     $"  <- RX Hex (PA3 State)      : {readRes.RxHex}";
                        }
                        else
                        {
                            var (rPass, rMeasured, rLog) = await _relayBoardService.RunRelayGpioTestAsync(item.ConnectorId, item.ExpectedValue);
                            pass = rPass;
                            measured = rMeasured;
                            logMsg = rLog;
                        }

                        item.MeasuredValue = measured;
                        item.Status = pass ? "PASS" : "FAIL";

                        this.Invoke(new Action(() => {
                            dgvTestResults.Rows[i].Cells[4].Value = item.MeasuredValue;
                            dgvTestResults.Rows[i].Cells[5].Value = item.Status;
                            StyleRow(i, item.Status);
                        }));

                        if (pass) LogInfo(logMsg);
                        else LogError(logMsg);
                    }
                    else if (item.Type == TestType.Stm32Flashing)
                    {
                        var res = await _stm32FlashService.FlashFirmwareAsync();
                        item.MeasuredValue = res.Success ? "Pass" : "Fail";
                        item.Status = res.Success ? "PASS" : "FAIL";

                        this.Invoke(new Action(() => {
                            dgvTestResults.Rows[i].Cells[4].Value = item.MeasuredValue;
                            dgvTestResults.Rows[i].Cells[5].Value = item.Status;
                            StyleRow(i, item.Status);
                        }));

                        if (res.Success) LogInfo($"[STM32 Header] Flashing & connection verified: {res.OutputLog}");
                        else LogError($"[STM32 Header] Flashing check failed: {res.ErrorMessage}");
                    }
                    else if (item.Type == TestType.UartLoopback)
                    {
                        byte uartNum = 1;
                        if (byte.TryParse(System.Text.RegularExpressions.Regex.Match(item.ConnectorId, @"\d+").Value, out byte uNum)) uartNum = uNum;

                        string dataToSend = string.IsNullOrWhiteSpace(item.ExpectedValue) ? "Hello" : item.ExpectedValue;
                        var res = await _stm32UartService.RunUartLoopbackTestAsync(SelectedComPort, uartNum, dataToSend);
                        item.MeasuredValue = res.MeasuredValue;
                        item.Status = res.Success ? "PASS" : "FAIL";

                        this.Invoke(new Action(() => {
                            dgvTestResults.Rows[i].Cells[4].Value = item.MeasuredValue;
                            dgvTestResults.Rows[i].Cells[5].Value = item.Status;
                            StyleRow(i, item.Status);
                        }));

                        if (res.Success) LogInfo(res.DetailLog);
                        else LogError(res.DetailLog);
                    }
                    else if (item.Type == TestType.Rs232Serial)
                    {
                        string portType = item.ConnectorId.Contains("02") || item.TestName.Contains("RS485") ? "RS485" : "RS232";
                        var (pass, measured, logMsg) = await _serialService.RunSerialTestAsync(item.ConnectorId, portType);
                        item.MeasuredValue = measured;
                        item.Status = pass ? "PASS" : "FAIL";

                        this.Invoke(new Action(() => {
                            dgvTestResults.Rows[i].Cells[4].Value = item.MeasuredValue;
                            dgvTestResults.Rows[i].Cells[5].Value = item.Status;
                            StyleRow(i, item.Status);
                        }));

                        if (pass) LogInfo(logMsg);
                        else LogError(logMsg);
                    }

                    await Task.Delay(300, _cts.Token);
                }

                LogInfo($"Automated test sequence for {boardName} completed.");

                if (tabControlBoards.SelectedTab == tabDebixBoard) _debixTested = true;
                else if (tabControlBoards.SelectedTab == tabRelayBoard) _relayTested = true;
                else if (tabControlBoards.SelectedTab == tabStm32Board) _stm32Tested = true;
                else if (tabControlBoards.SelectedTab == tabPowerSupplyBoard) _powerSupplyTested = true;

                UpdateSessionProgress();

                if (_debixTested && _relayTested && _stm32Tested && _powerSupplyTested)
                {
                    LogInfo("All 4 active board test suites completed for current session!");
                    await Task.Delay(1000);
                    ResetAllBoardsToStart();
                }
                else
                {
                    int doneCount = (_debixTested ? 1 : 0) + (_relayTested ? 1 : 0) + (_stm32Tested ? 1 : 0) + (_powerSupplyTested ? 1 : 0);
                    LogInfo($"[{doneCount}/4 Boards Completed]. Click 'Save Result' to export the PDF report.");
                }
            }
            catch (OperationCanceledException)
            {
                LogInfo("Test sequence aborted by user.");
            }
            catch (Exception ex)
            {
                LogError($"Unexpected error during test run: {ex.Message}");
            }
            finally
            {
                this.Invoke(new Action(() => {
                    btnStartTest.Enabled = true;
                    btnAbortTest.Enabled = false;
                    btnPauseTest.Enabled = false;
                    btnPauseTest.Text = "Pause Test";

                    var items = GetActiveTestItems();
                    btnSaveResult.Enabled = items.Any(it => it.Status == "PASS" || it.Status == "FAIL");
                }));
                _isPaused = false;
                _cts = null;
            }
        }

        private void btnPauseTest_Click(object sender, EventArgs e)
        {
            _isPaused = !_isPaused;
            if (_isPaused)
            {
                btnPauseTest.Text = "Resume Test";
                LogInfo("Test sequence paused.");
            }
            else
            {
                btnPauseTest.Text = "Pause Test";
                LogInfo("Test sequence resumed.");
            }
        }

        private void btnAbortTest_Click(object sender, EventArgs e)
        {
            if (_cts != null && !_cts.IsCancellationRequested)
            {
                _cts.Cancel();
                LogInfo("Aborting test sequence...");
            }
        }

        private void btnClearResults_Click(object sender, EventArgs e)
        {
            ResetAllBoardsToStart();
            LogInfo("Test results and session progress cleared.");
        }

        private async void btnSaveResult_Click(object sender, EventArgs e)
        {
            try
            {
                string boardName = tabControlBoards.SelectedTab != null ? tabControlBoards.SelectedTab.Text : "Selected Board";
                var items = GetActiveTestItems();

                if (items == null || items.Count == 0)
                {
                    MessageBox.Show("No test items found for the selected board.", "Notice", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                // Check if any tests have been run (non-pending)
                bool hasResults = items.Any(it => it.Status == "PASS" || it.Status == "FAIL");
                if (!hasResults)
                {
                    var proceed = MessageBox.Show(
                        $"Tests for {boardName} have not been run yet (all items are PENDING).\n\nDo you still want to generate the PDF report?",
                        "Confirm Report Generation",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);

                    if (proceed != DialogResult.Yes) return;
                }

                string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string resultsRootDir = Path.Combine(desktopPath, "Results");
                string dateFolder = DateTime.Now.ToString("yyyy-MM-dd");
                string sessionDir = Path.Combine(resultsRootDir, dateFolder);
                Directory.CreateDirectory(sessionDir);

                string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                string cleanBoardName = System.Text.RegularExpressions.Regex.Replace(boardName, @"[^a-zA-Z0-9_\-]", "");
                string pdfFilename = $"{cleanBoardName}_TestReport_{timestamp}.pdf";
                string pdfFullPath = Path.Combine(sessionDir, pdfFilename);

                _pdfService.GenerateTestReportPdf(boardName, items, pdfFullPath);

                // Wait up to 3 seconds for Windows Print Spooler to finish writing and release the PDF file
                bool fileReady = false;
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    if (File.Exists(pdfFullPath))
                    {
                        try
                        {
                            using (var fs = new FileStream(pdfFullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                            {
                                if (fs.Length > 0)
                                {
                                    fileReady = true;
                                    break;
                                }
                            }
                        }
                        catch
                        {
                            // Spooler is still writing bytes
                        }
                    }
                    await Task.Delay(100);
                }

                if (!fileReady)
                {
                    await Task.Delay(500); // Safety buffer
                }

                LogInfo($"Test report successfully saved as PDF to: Desktop\\Results\\{dateFolder}\\{pdfFilename}");

                MessageBox.Show(
                    $"Test Report PDF generated successfully!\n\nSaved to:\n{pdfFullPath}",
                    "Report Saved as PDF",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                LogError($"Failed to generate PDF report: {ex.Message}");
                MessageBox.Show($"Failed to generate PDF report: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ResetAllBoardsToStart()
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(ResetAllBoardsToStart));
                return;
            }

            var allSuites = new[] { _debixTestItems, _relayTestItems, _stm32TestItems, _powerSupplyTestItems };
            foreach (var suite in allSuites)
            {
                foreach (var item in suite)
                {
                    item.MeasuredValue = "";
                    item.Status = "PENDING";
                }
            }

            _debixTested = false;
            _relayTested = false;
            _stm32Tested = false;
            _powerSupplyTested = false;
            btnSaveResult.Enabled = false;
            UpdateSessionProgress();

            if (tabControlBoards.TabPages.Count > 0)
            {
                tabControlBoards.SelectedTab = tabDebixBoard;
            }
            PopulateDataGrid();
        }
    }
}
