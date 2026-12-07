namespace SecureVault.WinForms.Forms;

/// <summary>
/// Shows a password for 10 seconds, then closes itself. A MessageBox cannot close on a timer,
/// so this small dialog replaces it. The timer is a WinForms Timer, which ticks on the UI thread.
/// </summary>
public sealed class RevealDialog : Form
{
    private const int ShowSeconds = 10;
    private readonly TextBox _password;
    private readonly Label _countdown = new() { AutoSize = true, ForeColor = Color.DimGray };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private int _remaining = ShowSeconds;

    public RevealDialog(string name, string target, string account, string password)
    {
        Text = "Password";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(400, 190);

        _password = new TextBox
        {
            Text = password, ReadOnly = true, Dock = DockStyle.Top,
            Font = new Font(FontFamily.GenericMonospace, 12), BackColor = Color.White
        };
        var close = new Button { Text = "Close now", AutoSize = true, DialogResult = DialogResult.OK };
        AcceptButton = close;

        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(14) };
        layout.Controls.Add(new Label { Text = name, AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        layout.Controls.Add(new Label { Text = $"{account} @ {target}", AutoSize = true });
        layout.Controls.Add(new Label { Text = "Password:", AutoSize = true, Margin = new Padding(3, 10, 3, 0) });
        _password.Width = 360;
        layout.Controls.Add(_password);
        layout.Controls.Add(_countdown);
        layout.Controls.Add(close);
        Controls.Add(layout);

        UpdateCountdown();
        _timer.Tick += (_, _) =>
        {
            _remaining--;
            if (_remaining <= 0) Close();
            else UpdateCountdown();
        };
        _timer.Start();
        ActiveControl = close; // do not leave the password pre-selected
    }

    private void UpdateCountdown() => _countdown.Text = $"This window closes in {_remaining} s.";

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        _timer.Dispose();
        _password.Text = string.Empty; // do not leave it in the control after closing
        base.OnFormClosed(e);
    }
}
