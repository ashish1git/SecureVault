namespace SecureVault.WinForms.Forms;

/// <summary>Asks for a reason and a duration. Limits match the API (5 to 480 minutes).</summary>
public sealed class RequestAccessDialog : Form
{
    private readonly TextBox _reason = new() { Multiline = true, Dock = DockStyle.Fill, MaxLength = 500, ScrollBars = ScrollBars.Vertical };
    private readonly NumericUpDown _minutes = new() { Minimum = 5, Maximum = 480, Value = 30, Increment = 5, Width = 80 };
    private readonly Button _ok = new() { Text = "Send request", DialogResult = DialogResult.None, AutoSize = true };
    private readonly Button _cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };

    public string Reason => _reason.Text.Trim();
    public int Minutes => (int)_minutes.Value;

    public RequestAccessDialog(string credentialName)
    {
        Text = "Request access";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(420, 270);
        AcceptButton = null;
        CancelButton = _cancel;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(14) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        layout.Controls.Add(new Label { Text = $"Credential: {credentialName}", AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
        layout.Controls.Add(new Label { Text = "Why do you need access?", AutoSize = true, Margin = new Padding(3, 10, 3, 3) }, 0, 1);
        layout.Controls.Add(_reason, 0, 2);

        var durationRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 8, 0, 0) };
        durationRow.Controls.Add(new Label { Text = "For how many minutes (5-480)?", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 6, 0) });
        durationRow.Controls.Add(_minutes);
        layout.Controls.Add(durationRow, 0, 3);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        buttons.Controls.Add(_cancel);
        buttons.Controls.Add(_ok);
        layout.Controls.Add(buttons, 0, 4);
        Controls.Add(layout);

        _ok.Click += (_, _) =>
        {
            if (Reason.Length < 3)
            {
                MessageBox.Show(this, "Please give a reason (at least 3 characters).", "Request access",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                _reason.Focus();
                return;
            }
            DialogResult = DialogResult.OK;
        };
    }
}
