using SecureVault.WinForms.Api;

namespace SecureVault.WinForms.Forms;

public sealed class LoginForm : Form
{
    private readonly ApiClient _api;
    private readonly TextBox _username = new() { Dock = DockStyle.Fill };
    private readonly TextBox _password = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly Button _loginButton = new() { Text = "Log in", AutoSize = true, Anchor = AnchorStyles.Right };
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.Firebrick, MaximumSize = new Size(330, 0) };

    public LoginForm(ApiClient api)
    {
        _api = api;

        Text = "SecureVault - Log in";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(380, 210);
        AcceptButton = _loginButton; // Enter key logs in

        var title = new Label { Text = "SecureVault", Font = new Font(Font.FontFamily, 16, FontStyle.Bold), AutoSize = true };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Padding = new Padding(16) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.Controls.Add(title, 0, 0);
        grid.SetColumnSpan(title, 2);
        grid.Controls.Add(new Label { Text = "Username", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        grid.Controls.Add(_username, 1, 1);
        grid.Controls.Add(new Label { Text = "Password", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        grid.Controls.Add(_password, 1, 2);
        grid.Controls.Add(_loginButton, 1, 3);
        Controls.Add(grid);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(16, 0, 16, 0) };
        bottom.Controls.Add(_status);
        Controls.Add(bottom);

        _loginButton.Click += OnLoginClick;
    }

    // async void is only acceptable for event handlers: the event system cannot await a Task
    private async void OnLoginClick(object? sender, EventArgs e)
    {
        var username = _username.Text.Trim();
        if (username.Length == 0 || _password.Text.Length == 0)
        {
            _status.Text = "Enter your username and password.";
            return;
        }

        SetBusy(true);
        try
        {
            // The UI thread is free while we wait. The window keeps repainting and can be moved.
            var result = await _api.LoginAsync(username, _password.Text);

            if (result.Success)
            {
                DialogResult = DialogResult.OK; // closes the dialog
                return;
            }
            _status.Text = result.Error;
            _password.Clear();
            _password.Focus();
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _loginButton.Enabled = !busy;
        _username.Enabled = !busy;
        _password.Enabled = !busy;
        if (busy) _status.Text = "Signing in...";
        UseWaitCursor = busy;
    }
}
