using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace BoardlyApp.Forms
{
    public partial class ConnectorChecklistForm : Form
    {
        public ConnectorChecklistForm(string boardName, IEnumerable<string> items)
        {
            InitializeComponent();
            lblBoardTitle.Text = $"Connector Setup Checklist: {boardName}";

            chkList.Items.Clear();
            foreach (var item in items)
            {
                chkList.Items.Add(item, true);
            }
        }

        private void btnProceed_Click(object sender, EventArgs e)
        {
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }
    }
}
