using System.Drawing;
using System.Windows.Forms;

namespace BoardlyApp
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        private Panel panelHeader;
        private Label lblAppTitle;
        private Button btnFlashOs;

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
            this.lblAppTitle = new Label();
            this.btnFlashOs = new Button();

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
            this.btnAbortTest = new Button();
            this.btnPauseTest = new Button();

            this.txtLogConsole = new TextBox();

            // Form Properties
            this.Text = "Automated Board Tester Application";
            this.Size = new Size(1100, 750);
            this.MinimumSize = new Size(1000, 680);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(245, 245, 245);

            // Panel Header (Top Dark Bar)
            this.panelHeader.Dock = DockStyle.Top;
            this.panelHeader.Height = 45;
            this.panelHeader.BackColor = Color.FromArgb(50, 50, 50);

            this.lblAppTitle.Text = "Automated Board Tester Application";
            this.lblAppTitle.ForeColor = Color.White;
            this.lblAppTitle.Font = new Font("Segoe UI", 13F, FontStyle.Bold);
            this.lblAppTitle.Location = new Point(15, 8);
            this.lblAppTitle.AutoSize = true;

            // Flash OS Button
            this.btnFlashOs.Text = "Flash Linux OS Image";
            this.btnFlashOs.BackColor = Color.FromArgb(0, 102, 204);
            this.btnFlashOs.ForeColor = Color.White;
            this.btnFlashOs.FlatStyle = FlatStyle.Flat;
            this.btnFlashOs.FlatAppearance.BorderSize = 0;
            this.btnFlashOs.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            this.btnFlashOs.Size = new Size(170, 30);
            this.btnFlashOs.Location = new Point(905, 7);
            this.btnFlashOs.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this.btnFlashOs.Cursor = Cursors.Hand;
            this.btnFlashOs.Click += new System.EventHandler(this.btnFlashOs_Click);

            this.panelHeader.Controls.Add(this.lblAppTitle);
            this.panelHeader.Controls.Add(this.btnFlashOs);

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

            this.tabDebixBoard.Text = "i.MX8 Debix Board";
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
            this.panelControlButtons.ColumnCount = 4;
            this.panelControlButtons.RowCount = 1;
            this.panelControlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            this.panelControlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            this.panelControlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            this.panelControlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            this.panelControlButtons.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            this.panelControlButtons.Padding = new Padding(15, 8, 15, 8);

            Font btnFont = new Font("Segoe UI", 10.5F, FontStyle.Regular);
            Size btnSize = new Size(180, 42);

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
            this.panelControlButtons.Controls.Add(this.btnAbortTest, 2, 0);
            this.panelControlButtons.Controls.Add(this.btnPauseTest, 3, 0);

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
