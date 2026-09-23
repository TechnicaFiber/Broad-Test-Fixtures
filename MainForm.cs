using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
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

        private readonly AppFirmwareConfig _appConfig;
        private readonly Stm32FlashService _stm32FlashService;
        private readonly Imx8FlashService _imx8FlashService;

        private CancellationTokenSource? _cts;
        private bool _isPaused = false;

        private List<TestItem> _debixTestItems = new();
        private List<TestItem> _powerSupplyTestItems = new();
        private List<TestItem> _relayTestItems = new();

        private bool _debixTested = false;
        private bool _relayTested = false;
        private bool _powerSupplyTested = false;

        public MainForm()
        {
            InitializeComponent();
            _ethernetService = new EthernetTestService();
            _usbService = new UsbTestService();
            _powerSupplyService = new PowerSupplyTestService();
            _relayBoardService = new RelayBoardTestService();
            _serialService = new SerialTestService();

            _appConfig = FirmwareConfigService.LoadConfig();
            _stm32FlashService = new Stm32FlashService(_appConfig.Stm32Flashing);
            _imx8FlashService = new Imx8FlashService(_appConfig.Imx8Deployment, _appConfig.Imx8OsFlashing);

            InitializeTestItems();
            if (tabControlBoards.TabPages.Count > 0)
            {
                tabControlBoards.SelectedTab = tabDebixBoard;
            }
            PopulateDataGrid();
            UpdateSessionProgress();
            LogInfo("Application started (Automated Board Tester Application - Active Test Suite & Firmware Services Loaded).");
            LogInfo($"Loaded configuration from firmware_config.json [STM32 Header: {_appConfig.Stm32Flashing.TargetHeader}, i.MX8 IP: {_appConfig.Imx8Deployment.BoardIpAddress}]");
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
            if (_powerSupplyTested) completedCount++;

            if (completedCount == 3)
            {
                lblSessionProgress.Text = "Session Progress: 3/3 Boards Completed ✓ (Auto-Saved)";
                lblSessionProgress.ForeColor = Color.DarkGreen;
            }
            else
            {
                lblSessionProgress.Text = $"Session Progress: {completedCount}/3 Boards Completed";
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
                    TargetIpOrDrive = _appConfig?.Imx8Deployment?.BoardIpAddress ?? "192.168.24.50",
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
                    TargetIpOrDrive = "192.168.24.51",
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
                },
                new TestItem
                {
                    ConnectorId = "SBC-COM-01",
                    TestName = "RS232 Serial Port Tx/Rx Test",
                    ExpectedValue = "115200 Baud Pass",
                    MinValue = "Pass",
                    MaxValue = "Pass",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.Rs232Serial
                },
                new TestItem
                {
                    ConnectorId = "SBC-COM-02",
                    TestName = "RS485 Serial Port Tx/Rx Test",
                    ExpectedValue = "115200 Baud Pass",
                    MinValue = "Pass",
                    MaxValue = "Pass",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.Rs232Serial
                }
            };

            _powerSupplyTestItems = new List<TestItem>
            {
                new TestItem
                {
                    ConnectorId = "PSB-PWR-01",
                    TestName = "12V Main Output Rail Test",
                    ExpectedValue = "12.00 V",
                    MinValue = "11.40 V",
                    MaxValue = "12.60 V",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.PowerCheck
                },
                new TestItem
                {
                    ConnectorId = "PSB-PWR-02",
                    TestName = "5V Logic Output Rail Test",
                    ExpectedValue = "5.00 V",
                    MinValue = "4.75 V",
                    MaxValue = "5.25 V",
                    MeasuredValue = "",
                    Status = "PENDING",
                    Type = TestType.PowerCheck
                }
            };

            _relayTestItems = new List<TestItem>
            {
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
        }

        private void tabControlBoards_SelectedIndexChanged(object sender, EventArgs e)
        {
            PopulateDataGrid();

            if (tabControlBoards.SelectedTab == tabDebixBoard)
            {
                lblDirectModeNotice.Text = "Mode: i.MX8 Debix Board (Ethernet, USB, RS232 & RS485 Serial Testing)";
                LogInfo("Switched view: i.MX8 Debix Board.");
            }
            else if (tabControlBoards.SelectedTab == tabRelayBoard)
            {
                lblDirectModeNotice.Text = "Mode: Relay Board (12V/5V Power & 16-Channel GPIO Actuation Testing)";
                LogInfo("Switched view: Relay Board (34 Test Items).");
            }
            else if (tabControlBoards.SelectedTab == tabStm32Board)
            {
                lblDirectModeNotice.Text = "Mode: Relay Control Board (STM32 SWD Header J4 Flashing & 76 Test Items)";
                LogInfo("Switched view: Relay Control Board (STM32).");
            }
            else if (tabControlBoards.SelectedTab == tabPowerSupplyBoard)
            {
                lblDirectModeNotice.Text = "Mode: Power Supply Board (12V Main Rail & 5V Logic Rail Voltage Testing)";
                LogInfo("Switched view: Power Supply Board (2 Test Items).");
            }
            else
            {
                string tabName = tabControlBoards.SelectedTab != null ? tabControlBoards.SelectedTab.Text : "Empty Tab";
                lblDirectModeNotice.Text = $"Mode: {tabName} (Empty Tab)";
                LogInfo($"Switched view: {tabName} (No test items).");
            }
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
            else if (tabControlBoards.SelectedTab == tabRelayBoard || tabControlBoards.SelectedTab == tabStm32Board)
            {
                return _relayTestItems;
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

        private async void btnFlashOs_Click(object sender, EventArgs e)
        {
            var confirm = MessageBox.Show(
                "Do you want to run the 1-Go Automated Debian OS & FRMC Flashing sequence on the connected i.MX8 board?",
                "Flash Linux OS Image",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes) return;

            LogInfo("Starting Automated 1-Go Linux OS & FRMC Flashing...");
            btnStartTest.Enabled = false;
            btnFlashOs.Enabled = false;

            try
            {
                var flashResult = await _imx8FlashService.FlashUnifiedOsAndFrmcAsync(logMsg => LogInfo(logMsg));
                if (flashResult.Success)
                {
                    MessageBox.Show("i.MX8 Debian OS & FRMC Flashed Successfully!", "Flashing Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show($"OS Flashing Failed: {flashResult.ErrorMessage}", "Flashing Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                LogError($"OS Flashing exception: {ex.Message}");
            }
            finally
            {
                btnStartTest.Enabled = true;
                btnFlashOs.Enabled = true;
            }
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

            // Step 1: Connector Setup Guidance Popup
            string boardName = tabControlBoards.SelectedTab != null ? tabControlBoards.SelectedTab.Text : "Selected Board";
            List<string> connectorChecklist = new List<string>();

            if (tabControlBoards.SelectedTab == tabDebixBoard)
            {
                connectorChecklist.Add("USB OTG Cable connected to Laptop (for 1-Go OS & FRMC Flashing)");
                connectorChecklist.Add("Ethernet Cable connected to Port 1 (192.168.1.X)");
                connectorChecklist.Add("Ethernet Cable connected to Port 2 (192.168.2.X)");
                connectorChecklist.Add("RS232 Loopback Cable connected to COM-01");
                connectorChecklist.Add("RS485 Loopback Cable connected to COM-02");
                connectorChecklist.Add("12V Main Board Power Supply Cable connected");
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
                connectorChecklist.Add("5V Logic Rail Probe connected");
            }

            using (var checklistDialog = new ConnectorChecklistForm(boardName, connectorChecklist))
            {
                if (checklistDialog.ShowDialog() != DialogResult.OK)
                {
                    LogInfo($"Operator cancelled test sequence for {boardName}.");
                    return;
                }
            }

            _cts = new CancellationTokenSource();
            btnStartTest.Enabled = false;
            btnAbortTest.Enabled = true;
            btnPauseTest.Enabled = true;

            LogInfo($"Starting automated test sequence for {boardName}...");

            try
            {
                // Step 2: Automated Pre-Test Flashing Phase
                if (tabControlBoards.SelectedTab == tabDebixBoard)
                {
                    LogInfo("Executing Automated 1-Go Linux OS & FRMC Release Flashing on i.MX8...");
                    var flashResult = await _imx8FlashService.FlashUnifiedOsAndFrmcAsync(logMsg => LogInfo(logMsg));
                    if (!flashResult.Success)
                    {
                        LogError($"i.MX8 OS & FRMC Flashing failed: {flashResult.ErrorMessage}");
                    }
                    else
                    {
                        LogInfo("[i.MX8 Action Required] Please set DIP Switch SW1 = 0100 (eMMC Boot Mode) and press RESET button.");
                        Action showPromptAction = () =>
                        {
                            MessageBox.Show(this,
                                "Linux OS Flashing Complete!\n\n" +
                                "Please complete the following steps before continuing:\n\n" +
                                "1. Set DIP Switch SW1 = 0100 (eMMC Boot Mode).\n" +
                                "2. Press the hardware RESET button on the board.\n" +
                                "3. Wait a few seconds for Linux to boot.\n\n" +
                                "Click OK to start Ethernet, USB, and Serial Loopback tests.",
                                "Switch to eMMC Boot Mode (SW1 = 0100)",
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
                else if (tabControlBoards.SelectedTab == tabStm32Board || tabControlBoards.SelectedTab == tabRelayBoard)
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
                        if (item.ConnectorId == "SBC-ETH-02")
                            item.TargetIpOrDrive = "192.168.24.51";
                        else
                            item.TargetIpOrDrive = _appConfig?.Imx8Deployment?.BoardIpAddress ?? "192.168.1.50";

                        var (pass, measured, logMsg) = await _ethernetService.RunPingTestAsync(item.TargetIpOrDrive);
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
                        var (pass, measured, logMsg) = await _usbService.RunUsbReadWriteTestAsync(item.TargetIpOrDrive);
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

                        var (pass, measured, logMsg) = await _powerSupplyService.RunPowerRailTestAsync(item.ConnectorId, item.ExpectedValue, minLimit, maxLimit);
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
                        var (pass, measured, logMsg) = await _relayBoardService.RunRelayGpioTestAsync(item.ConnectorId, item.ExpectedValue);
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
                else if (tabControlBoards.SelectedTab == tabRelayBoard || tabControlBoards.SelectedTab == tabStm32Board) _relayTested = true;
                else if (tabControlBoards.SelectedTab == tabPowerSupplyBoard) _powerSupplyTested = true;

                UpdateSessionProgress();

                if (_debixTested && _relayTested && _powerSupplyTested)
                {
                    LogInfo("All 3 active board test suites completed for current session! Auto-generating consolidated report...");
                    AutoSaveResults();
                    await Task.Delay(1000);
                    ResetAllBoardsToStart();
                }
                else
                {
                    int doneCount = (_debixTested ? 1 : 0) + (_relayTested ? 1 : 0) + (_powerSupplyTested ? 1 : 0);
                    LogInfo($"[{doneCount}/3 Boards Completed] Auto-save will trigger as soon as all board tests are finished.");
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

        private void ResetAllBoardsToStart()
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(ResetAllBoardsToStart));
                return;
            }

            var allSuites = new[] { _debixTestItems, _relayTestItems, _powerSupplyTestItems };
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
            _powerSupplyTested = false;
            UpdateSessionProgress();

            if (tabControlBoards.TabPages.Count > 0)
            {
                tabControlBoards.SelectedTab = tabDebixBoard;
            }
            PopulateDataGrid();
        }

        private void AutoSaveResults()
        {
            try
            {
                string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string resultsRootDir = Path.Combine(desktopPath, "Results");

                string dateFolder = DateTime.Now.ToString("yyyy-MM-dd");
                string sessionDir = Path.Combine(resultsRootDir, dateFolder);

                Directory.CreateDirectory(sessionDir);

                string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                string csvFilename = $"BoardTestResult_{timestamp}.csv";
                string csvFullPath = Path.Combine(sessionDir, csvFilename);

                using (var sw = new StreamWriter(csvFullPath, false, new System.Text.UTF8Encoding(true)))
                {
                    sw.WriteLine($"Automated Board Test Report - Execution Date: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                    sw.WriteLine();

                    var allBoardSuites = new (string BoardName, List<TestItem> Items)[]
                    {
                        ("i.MX8 Debix Board", _debixTestItems),
                        ("Relay Board", _relayTestItems),
                        ("Power Supply Board", _powerSupplyTestItems)
                    };

                    foreach (var suite in allBoardSuites)
                    {
                        sw.WriteLine(suite.BoardName);
                        sw.WriteLine("Connector ID,Test Name,Expected Value,Min Value,Max Value,Measured Value,Pass/Fail");

                        foreach (var item in suite.Items)
                        {
                            string connId = item.ConnectorId.Replace("→", "->");
                            sw.WriteLine($"\"{connId}\",\"{item.TestName}\",\"{item.ExpectedValue}\",\"{item.MinValue}\",\"{item.MaxValue}\",\"{item.MeasuredValue}\",\"{item.Status}\"");
                        }

                        sw.WriteLine();
                    }
                }

                LogInfo($"Auto-saved test results to: Desktop\\Results\\{dateFolder}\\{csvFilename}");
            }
            catch (Exception ex)
            {
                LogError($"Failed to auto-save results: {ex.Message}");
            }
        }
    }
}
