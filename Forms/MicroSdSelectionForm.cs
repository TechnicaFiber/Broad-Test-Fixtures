using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using BoardlyApp.Services;

namespace BoardlyApp.Forms
{
    /// <summary>
    /// Prompts the operator to select a removable MicroSD / USB card drive before flashing Version 3 (CM4 Lite).
    /// </summary>
    public class MicroSdSelectionForm : Form
    {
        private readonly Panel _headerPanel;
        private readonly Label _lblTitle;
        private readonly Label _lblImage;
        private readonly Label _lblInstruction;
        private readonly ListBox _lstDrives;
        private readonly Label _lblWarning;
        private readonly Button _btnRefresh;
        private readonly Button _btnFlash;
        private readonly Button _btnCancel;

        private readonly Func<List<PhysicalDiskInfo>> _loadDisks;

        public PhysicalDiskInfo? SelectedDisk { get; private set; }

        public MicroSdSelectionForm(string profileName, string imagePath, Func<List<PhysicalDiskInfo>> loadDisks)
        {
            _loadDisks = loadDisks ?? throw new ArgumentNullException(nameof(loadDisks));

            Text = "BoardTester - Select MicroSD Card";
            BackColor = Color.White;
            ClientSize = new Size(560, 380);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;

            _headerPanel = new Panel
            {
                BackColor = Color.FromArgb(0, 51, 102),
                Dock = DockStyle.Top,
                Size = new Size(560, 58)
            };

            _lblTitle = new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 16),
                Text = $"Select MicroSD Drive: {profileName}"
            };
            _headerPanel.Controls.Add(_lblTitle);

            _lblImage = new Label
            {
                AutoSize = false,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                ForeColor = Color.FromArgb(70, 80, 95),
                Location = new Point(18, 68),
                Size = new Size(524, 22),
                Text = $"OS Image: {imagePath}"
            };

            _lblInstruction = new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(40, 40, 40),
                Location = new Point(18, 94),
                Text = "Select the target removable MicroSD card drive (internal OS disk is excluded):"
            };

            _lstDrives = new ListBox
            {
                Font = new Font("Consolas", 9.5F, FontStyle.Regular),
                Location = new Point(20, 122),
                Size = new Size(520, 140),
                HorizontalScrollbar = true
            };
            _lstDrives.SelectedIndexChanged += (s, e) => UpdateButtons();
            _lstDrives.DoubleClick += (s, e) => ConfirmSelection();

            _lblWarning = new Label
            {
                AutoSize = false,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(180, 30, 30),
                Location = new Point(20, 272),
                Size = new Size(520, 36),
                Text = "WARNING: All existing partitions and data on the selected drive will be erased during flashing. Remove other USB pendrives if unsure."
            };

            _btnCancel = new Button
            {
                BackColor = Color.FromArgb(230, 230, 230),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = Color.FromArgb(51, 51, 51),
                Location = new Point(20, 320),
                Size = new Size(120, 40),
                Text = "Cancel",
                UseVisualStyleBackColor = false
            };
            _btnCancel.Click += (s, e) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            _btnRefresh = new Button
            {
                BackColor = Color.FromArgb(240, 244, 248),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = Color.FromArgb(0, 51, 102),
                Location = new Point(150, 320),
                Size = new Size(140, 40),
                Text = "Refresh Drives",
                UseVisualStyleBackColor = false
            };
            _btnRefresh.Click += (s, e) => PopulateDrives();

            _btnFlash = new Button
            {
                BackColor = Color.FromArgb(0, 102, 204),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(304, 320),
                Size = new Size(236, 40),
                Text = "Flash Selected MicroSD",
                UseVisualStyleBackColor = false,
                Enabled = false
            };
            _btnFlash.Click += (s, e) => ConfirmSelection();

            Controls.Add(_headerPanel);
            Controls.Add(_lblImage);
            Controls.Add(_lblInstruction);
            Controls.Add(_lstDrives);
            Controls.Add(_lblWarning);
            Controls.Add(_btnCancel);
            Controls.Add(_btnRefresh);
            Controls.Add(_btnFlash);

            PopulateDrives();
        }

        private void PopulateDrives()
        {
            _lstDrives.Items.Clear();
            List<PhysicalDiskInfo> disks = _loadDisks();

            if (disks.Count == 0)
            {
                _lstDrives.Items.Add("No removable / USB MicroSD drives detected (>= 4 GB). Insert MicroSD card and click 'Refresh Drives'.");
                _btnFlash.Enabled = false;
                return;
            }

            foreach (var disk in disks)
            {
                _lstDrives.Items.Add(disk);
            }

            if (_lstDrives.Items.Count == 1 && _lstDrives.Items[0] is PhysicalDiskInfo)
            {
                _lstDrives.SelectedIndex = 0;
            }

            UpdateButtons();
        }

        private void UpdateButtons()
        {
            _btnFlash.Enabled = _lstDrives.SelectedItem is PhysicalDiskInfo;
        }

        private void ConfirmSelection()
        {
            if (_lstDrives.SelectedItem is not PhysicalDiskInfo disk)
                return;

            var confirm = MessageBox.Show(
                this,
                $"Erase ALL data and flash Version 3 OS image to:\n\n{disk}\n\nContinue?",
                "Confirm MicroSD Erase & Flash",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm != DialogResult.Yes)
                return;

            SelectedDisk = disk;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
