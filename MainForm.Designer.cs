using System.Drawing;
using System.Windows.Forms;

namespace BoardlyApp
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        private Panel panelHeader;
        private FlowLayoutPanel flowHeader;
        private Label lblAppTitle;
        private Label lblComPortTag;
        private ComboBox cmbComPorts;
        private Button btnRefreshCom;
        private Button btnConnectSerial;
        private Label lblComStatus;
        private Label lblBoardVersion;
        private ComboBox cmbBoardVersion;

        private Panel panelConnection;
        private Label lblDirectModeNotice;
        private Label lblSessionProgress;

        private TabControl tabControlBoards;
        private TabPage tabDebixBoard;
        private TabPage tabRelayBoard;
        private TabPage tabStm32Board;
        private TabPage tabPowerSupplyBoard;

        private DataGridView dgvTestResults;
        private DataGridViewTextBoxColumn colConnectorId;
        private DataGridViewTextBoxColumn colExpectedVal;
        private DataGridViewTextBoxColumn colMinVal;
        private DataGridViewTextBoxColumn colMaxVal;
        private DataGridViewTextBoxColumn colMeasuredVal;
        private DataGridViewTextBoxColumn colPassFail;

        private TableLayoutPanel panelControlButtons;
        private Button btnStartTest;
        private Button btnClearResults;
        private Button btnSaveResult;
        private Button btnAbortTest;
        private Button btnPauseTest;

        private TextBox txtLogConsole;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.panelHeader = new Panel();
            this.flowHeader = new FlowLayoutPanel();
            this.lblAppTitle = new Label();
            this.lblComPortTag = new Label();
            this.cmbComPorts = new ComboBox();
            this.btnRefreshCom = new Button();
            this.btnConnectSerial = new Button();
            this.lblComStatus = new Label();
            this.lblBoardVersion = new Label();
            this.cmbBoardVersion = new ComboBox();

            this.panelConnection = new Panel();
            this.lblDirectModeNotice = new Label();
            this.lblSessionProgress = new Label();

            this.tabControlBoards = new TabControl();
            this.tabDebixBoard = new TabPage();
            this.tabRelayBoard = new TabPage();
            this.tabStm32Board = new TabPage();
            this.tabPowerSupplyBoard = new TabPage();

            this.dgvTestResults = new DataGridView();
            this.colConnectorId = new DataGridViewTextBoxColumn();
            this.colExpectedVal = new DataGridViewTextBoxColumn();
            this.colMinVal = new DataGridViewTextBoxColumn();
            this.colMaxVal = new DataGridViewTextBoxColumn();
            this.colMeasuredVal = new DataGridViewTextBoxColumn();
            this.colPassFail = new DataGridViewTextBoxColumn();

            this.panelControlButtons = new TableLayoutPanel();
            this.btnStartTest = new Button();
            this.btnClearResults = new Button();
            this.btnSaveResult = new Button();
            this.btnAbortTest = new Button();
            this.btnPauseTest = new Button();

            this.txtLogConsole = new TextBox();

            // Form Properties
            this.Text = "Automated Board Tester Application";
            this.Size = new Size(1250, 750);
            this.MinimumSize = new Size(1100, 680);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(245, 245, 245);

            // Panel Header (Top Dark Bar)
            this.panelHeader.Dock = DockStyle.Top;
            this.panelHeader.Height = 45;
            this.panelHeader.BackColor = Color.FromArgb(50, 50, 50);

            // Flow Header Panel for Auto-Alignment
            this.flowHeader.Dock = DockStyle.Fill;
            this.flowHeader.BackColor = Color.FromArgb(50, 50, 50);
            this.flowHeader.WrapContents = false;
            this.flowHeader.Padding = new Padding(10, 8, 10, 6);
            this.flowHeader.AutoScroll = false;

            // 1. App Title
            this.lblAppTitle.Text = "Board Tester";
            this.lblAppTitle.ForeColor = Color.White;
            this.lblAppTitle.Font = new Font("Segoe UI", 11.5F, FontStyle.Bold);
            this.lblAppTitle.Margin = new Padding(0, 3, 20, 0);
            this.lblAppTitle.AutoSize = true;

            // 2. COM Port Tag Label
            this.lblComPortTag.Text = "COM Port:";
            this.lblComPortTag.ForeColor = Color.White;
            this.lblComPortTag.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            this.lblComPortTag.Margin = new Padding(0, 5, 5, 0);
            this.lblComPortTag.AutoSize = true;

            // 3. COM Port Dropdown
            this.cmbComPorts.Size = new Size(110, 26);
            this.cmbComPorts.Margin = new Padding(0, 1, 10, 0);
            this.cmbComPorts.DropDownStyle = ComboBoxStyle.DropDownList;
            this.cmbComPorts.Font = new Font("Segoe UI", 9F, FontStyle.Regular);

            // 4. Refresh COM Button
            this.btnRefreshCom.Text = "Refresh";
            this.btnRefreshCom.BackColor = Color.FromArgb(80, 80, 80);
            this.btnRefreshCom.ForeColor = Color.White;
            this.btnRefreshCom.FlatStyle = FlatStyle.Flat;
            this.btnRefreshCom.FlatAppearance.BorderSize = 0;
            this.btnRefreshCom.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            this.btnRefreshCom.Size = new Size(80, 27);
            this.btnRefreshCom.Margin = new Padding(0, 0, 10, 0);
            this.btnRefreshCom.Cursor = Cursors.Hand;
            this.btnRefreshCom.Click += new System.EventHandler(this.btnRefreshCom_Click);

            // 5. Connect / Disconnect Button (110px width so "Disconnect" never truncates!)
            this.btnConnectSerial.Text = "Connect";
            this.btnConnectSerial.BackColor = Color.FromArgb(40, 167, 69);
            this.btnConnectSerial.ForeColor = Color.White;
            this.btnConnectSerial.FlatStyle = FlatStyle.Flat;
            this.btnConnectSerial.FlatAppearance.BorderSize = 0;
            this.btnConnectSerial.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            this.btnConnectSerial.Size = new Size(110, 27);
            this.btnConnectSerial.Margin = new Padding(0, 0, 12, 0);
            this.btnConnectSerial.Cursor = Cursors.Hand;
            this.btnConnectSerial.Click += new System.EventHandler(this.btnConnectSerial_Click);

            // 6. COM Status Label
            this.lblComStatus.Text = "● Disconnected";
            this.lblComStatus.ForeColor = Color.LightGray;
            this.lblComStatus.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            this.lblComStatus.Margin = new Padding(0, 5, 20, 0);
            this.lblComStatus.AutoSize = true;

            // 7. Board Version Tag
            this.lblBoardVersion.Text = "Board Version:";
            this.lblBoardVersion.ForeColor = Color.White;
            this.lblBoardVersion.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            this.lblBoardVersion.Margin = new Padding(15, 5, 5, 0);
            this.lblBoardVersion.AutoSize = true;

            // 8. Board Version Dropdown
            this.cmbBoardVersion.Size = new Size(340, 26);
            this.cmbBoardVersion.Margin = new Padding(0, 1, 10, 0);
            this.cmbBoardVersion.DropDownStyle = ComboBoxStyle.DropDownList;
            this.cmbBoardVersion.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            this.cmbBoardVersion.SelectedIndexChanged += new System.EventHandler(this.cmbBoardVersion_SelectedIndexChanged);

            // Add Controls in Sequential Order to Flow Layout
            this.flowHeader.Controls.Add(this.lblAppTitle);
            this.flowHeader.Controls.Add(this.lblComPortTag);
            this.flowHeader.Controls.Add(this.cmbComPorts);
            this.flowHeader.Controls.Add(this.btnRefreshCom);
            this.flowHeader.Controls.Add(this.btnConnectSerial);
            this.flowHeader.Controls.Add(this.lblComStatus);
            this.flowHeader.Controls.Add(this.lblBoardVersion);
            this.flowHeader.Controls.Add(this.cmbBoardVersion);

            this.panelHeader.Controls.Add(this.flowHeader);

            // Panel Connection Strip
            this.panelConnection.Dock = DockStyle.Top;
            this.panelConnection.Height = 42;
            this.panelConnection.BackColor = Color.White;
            this.panelConnection.Padding = new Padding(15, 8, 15, 8);

            this.lblDirectModeNotice.Text = "Mode: Direct Ethernet & USB Testing";
            this.lblDirectModeNotice.ForeColor = Color.FromArgb(0, 102, 204);
            this.lblDirectModeNotice.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            this.lblDirectModeNotice.Location = new Point(20, 10);
            this.lblDirectModeNotice.AutoSize = true;

            this.lblSessionProgress.Text = "Session Progress: 0/3 Boards Completed";
            this.lblSessionProgress.ForeColor = Color.FromArgb(0, 102, 204);
            this.lblSessionProgress.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            this.lblSessionProgress.Location = new Point(760, 10);
            this.lblSessionProgress.AutoSize = true;
            this.lblSessionProgress.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            this.panelConnection.Controls.Add(this.lblDirectModeNotice);
            this.panelConnection.Controls.Add(this.lblSessionProgress);

            // Tab Control
            this.tabControlBoards.Dock = DockStyle.Top;
            this.tabControlBoards.Height = 35;
            this.tabControlBoards.Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
            this.tabControlBoards.SelectedIndexChanged += new System.EventHandler(this.tabControlBoards_SelectedIndexChanged);

            this.tabDebixBoard.Text = "Raspberry Pi CM4";
            this.tabRelayBoard.Text = "Relay Board";
            this.tabStm32Board.Text = "Relay Control Board";
            this.tabPowerSupplyBoard.Text = "Power Supply Board";

            this.tabControlBoards.TabPages.Add(this.tabDebixBoard);
            this.tabControlBoards.TabPages.Add(this.tabRelayBoard);
            this.tabControlBoards.TabPages.Add(this.tabStm32Board);
            this.tabControlBoards.TabPages.Add(this.tabPowerSupplyBoard);

            // DataGridView
            this.dgvTestResults.Dock = DockStyle.Fill;
            this.dgvTestResults.AllowUserToAddRows = false;
            this.dgvTestResults.AllowUserToDeleteRows = false;
            this.dgvTestResults.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            this.dgvTestResults.BackgroundColor = Color.Gray;
            this.dgvTestResults.BorderStyle = BorderStyle.Fixed3D;
            this.dgvTestResults.ColumnHeadersHeight = 32;
            this.dgvTestResults.RowHeadersWidth = 40;

            this.colConnectorId.HeaderText = "Connector ID";
            this.colExpectedVal.HeaderText = "Expected Value";
            this.colMinVal.HeaderText = "Min Value";
            this.colMaxVal.HeaderText = "Max Value";
            this.colMeasuredVal.HeaderText = "Measured Value";
            this.colPassFail.HeaderText = "Pass/Fail";

            this.dgvTestResults.Columns.AddRange(new DataGridViewColumn[] {
                this.colConnectorId,
                this.colExpectedVal,
                this.colMinVal,
                this.colMaxVal,
                this.colMeasuredVal,
                this.colPassFail
            });

            // Control Buttons Panel
            this.panelControlButtons.Dock = DockStyle.Bottom;
            this.panelControlButtons.Height = 65;
            this.panelControlButtons.BackColor = Color.FromArgb(245, 245, 245);
            this.panelControlButtons.ColumnCount = 5;
            this.panelControlButtons.RowCount = 1;
            this.panelControlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            this.panelControlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            this.panelControlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            this.panelControlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            this.panelControlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            this.panelControlButtons.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this.panelControlButtons.Padding = new Padding(15, 8, 15, 8);

            Font btnFont = new Font("Segoe UI", 10.5F, FontStyle.Regular);
            Size btnSize = new Size(160, 42);

            this.btnStartTest.Text = "Start Test";
            this.btnStartTest.Size = btnSize;
            this.btnStartTest.Anchor = AnchorStyles.None;
            this.btnStartTest.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
            this.btnStartTest.UseVisualStyleBackColor = true;
            this.btnStartTest.Click += new System.EventHandler(this.btnStartTest_Click);

            this.btnClearResults.Text = "Clear Results";
            this.btnClearResults.Size = btnSize;
            this.btnClearResults.Anchor = AnchorStyles.None;
            this.btnClearResults.Font = btnFont;
            this.btnClearResults.UseVisualStyleBackColor = true;
            this.btnClearResults.Click += new System.EventHandler(this.btnClearResults_Click);

            this.btnSaveResult.Text = "Save Result";
            this.btnSaveResult.Size = btnSize;
            this.btnSaveResult.Anchor = AnchorStyles.None;
            this.btnSaveResult.Font = btnFont;
            this.btnSaveResult.Enabled = false;
            this.btnSaveResult.UseVisualStyleBackColor = true;
            this.btnSaveResult.Click += new System.EventHandler(this.btnSaveResult_Click);

            this.btnAbortTest.Text = "Abort Test";
            this.btnAbortTest.Size = btnSize;
            this.btnAbortTest.Anchor = AnchorStyles.None;
            this.btnAbortTest.Font = btnFont;
            this.btnAbortTest.Enabled = false;
            this.btnAbortTest.UseVisualStyleBackColor = true;
            this.btnAbortTest.Click += new System.EventHandler(this.btnAbortTest_Click);

            this.btnPauseTest.Text = "Pause Test";
            this.btnPauseTest.Size = btnSize;
            this.btnPauseTest.Anchor = AnchorStyles.None;
            this.btnPauseTest.Font = btnFont;
            this.btnPauseTest.Enabled = false;
            this.btnPauseTest.UseVisualStyleBackColor = true;
            this.btnPauseTest.Click += new System.EventHandler(this.btnPauseTest_Click);

            this.panelControlButtons.Controls.Add(this.btnStartTest, 0, 0);
            this.panelControlButtons.Controls.Add(this.btnClearResults, 1, 0);
            this.panelControlButtons.Controls.Add(this.btnSaveResult, 2, 0);
            this.panelControlButtons.Controls.Add(this.btnPauseTest, 3, 0);
            this.panelControlButtons.Controls.Add(this.btnAbortTest, 4, 0);

            // Log Console
            this.txtLogConsole.Dock = DockStyle.Bottom;
            this.txtLogConsole.Height = 150;
            this.txtLogConsole.Multiline = true;
            this.txtLogConsole.ReadOnly = true;
            this.txtLogConsole.ScrollBars = ScrollBars.Vertical;
            this.txtLogConsole.Font = new Font("Consolas", 9.5F, FontStyle.Regular);
            this.txtLogConsole.BackColor = Color.White;
            this.txtLogConsole.ForeColor = Color.Black;

            // Adding Controls to Main Form
            this.Controls.Add(this.dgvTestResults);
            this.Controls.Add(this.panelControlButtons);
            this.Controls.Add(this.txtLogConsole);
            this.Controls.Add(this.tabControlBoards);
            this.Controls.Add(this.panelConnection);
            this.Controls.Add(this.panelHeader);

            ((System.ComponentModel.ISupportInitialize)(this.dgvTestResults)).EndInit();
            this.ResumeLayout(false);
        }
    }
}
