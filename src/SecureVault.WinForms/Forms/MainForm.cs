using SecureVault.WinForms.Api;

namespace SecureVault.WinForms.Forms;

public sealed class MainForm : Form
{
    private readonly ApiClient _api;
    private readonly bool _canRequest;   // User, Approver (an Admin can already reveal everything)
    private readonly bool _canApprove;   // Approver, Admin

    private readonly DataGridView _vaultGrid = MakeGrid();
    private readonly DataGridView _mineGrid = MakeGrid();
    private readonly DataGridView _pendingGrid = MakeGrid();
    private readonly List<Button> _actionButtons = [];

    private readonly ToolStripStatusLabel _status = new() { Text = "Ready", Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripProgressBar _progress = new() { Style = ProgressBarStyle.Marquee, Visible = false, Width = 120 };
    private bool _busy;
    private string? _busyMessage;
    private bool _ending;

    /// <summary>True when the user pressed Log out or the session expired (Program shows the login again).</summary>
    public bool LoggedOut { get; private set; }

    public MainForm(ApiClient api)
    {
        _api = api;
        _canRequest = api.Role is "User" or "Approver";
        _canApprove = api.Role is "Approver" or "Admin";

        Text = "SecureVault";
        ClientSize = new Size(900, 540);
        MinimumSize = new Size(720, 420);
        StartPosition = FormStartPosition.CenterScreen;

        // Docking order: the control added LAST is docked FIRST, so add Fill first, then Top / Bottom
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildVaultTab());
        if (_canRequest) tabs.TabPages.Add(BuildMineTab());
        if (_canApprove) tabs.TabPages.Add(BuildApprovalsTab()); // only Approver / Admin ever see this tab
        Controls.Add(tabs);
        Controls.Add(BuildHeader());
        Controls.Add(BuildStatusBar());

        _api.SessionExpired += OnSessionExpired;
        FormClosed += (_, _) => _api.SessionExpired -= OnSessionExpired;
        Shown += async (_, _) => await RunBusyAsync("Loading...", LoadAllAsync);
    }

    // ---------- layout ----------

    private Control BuildHeader()
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(10, 6, 10, 6) };
        var logout = new Button { Text = "Log out", Dock = DockStyle.Right, AutoSize = true };
        logout.Click += (_, _) => { LoggedOut = true; Close(); };
        var who = new Label
        {
            Text = $"Logged in as {_api.Username} ({_api.Role})", Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, Font = new Font(Font, FontStyle.Bold)
        };
        panel.Controls.Add(who);
        panel.Controls.Add(logout);
        return panel;
    }

    private Control BuildStatusBar()
    {
        var bar = new StatusStrip { Dock = DockStyle.Bottom };
        bar.Items.Add(_status);
        bar.Items.Add(_progress);
        return bar;
    }

    private TabPage BuildVaultTab()
    {
        AddColumn(_vaultGrid, "Name", nameof(CredentialRow.Name), 28);
        AddColumn(_vaultGrid, "Target system", nameof(CredentialRow.TargetSystem), 30);
        AddColumn(_vaultGrid, "Account", nameof(CredentialRow.Account), 22);
        AddColumn(_vaultGrid, "Created", nameof(CredentialRow.Created), 20);

        var refresh = Action("Refresh", () => RunBusyAsync("Loading credentials...", LoadVaultAsync));
        var buttons = new List<Button> { refresh };
        if (_canRequest) buttons.Add(Action("Request access", RequestAccessAsync));
        buttons.Add(Action("Reveal", RevealAsync));
        return BuildTab("Vault", _vaultGrid, buttons);
    }

    private TabPage BuildMineTab()
    {
        AddColumn(_mineGrid, "Credential", nameof(RequestRow.CredentialName), 22);
        AddColumn(_mineGrid, "Status", nameof(RequestRow.Status), 12);
        AddColumn(_mineGrid, "Minutes", nameof(RequestRow.Minutes), 9);
        AddColumn(_mineGrid, "Requested", nameof(RequestRow.Requested), 17);
        AddColumn(_mineGrid, "Access until", nameof(RequestRow.Expires), 17);
        AddColumn(_mineGrid, "Reason", nameof(RequestRow.Reason), 30);

        var refresh = Action("Refresh", () => RunBusyAsync("Loading your requests...", LoadMineAsync));
        return BuildTab("My requests", _mineGrid, [refresh]);
    }

    private TabPage BuildApprovalsTab()
    {
        AddColumn(_pendingGrid, "Credential", nameof(RequestRow.CredentialName), 20);
        AddColumn(_pendingGrid, "Requested by", nameof(RequestRow.RequestedBy), 14);
        AddColumn(_pendingGrid, "Minutes", nameof(RequestRow.Minutes), 9);
        AddColumn(_pendingGrid, "Requested", nameof(RequestRow.Requested), 17);
        AddColumn(_pendingGrid, "Reason", nameof(RequestRow.Reason), 40);

        var refresh = Action("Refresh", () => RunBusyAsync("Loading pending requests...", LoadPendingAsync));
        var approve = Action("Approve", () => DecideAsync(approve: true));
        var reject = Action("Reject", () => DecideAsync(approve: false));
        return BuildTab("Approvals", _pendingGrid, [refresh, approve, reject]);
    }

    private static TabPage BuildTab(string title, DataGridView grid, List<Button> buttons)
    {
        var page = new TabPage(title);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(6), FlowDirection = FlowDirection.LeftToRight };
        foreach (var b in buttons) bar.Controls.Add(b);
        page.Controls.Add(grid);
        page.Controls.Add(bar);
        return page;
    }

    private Button Action(string text, Func<Task> onClick)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(110, 28) };
        // async void lambda: allowed for event handlers. Everything inside goes through RunBusyAsync, which catches errors.
        button.Click += async (_, _) => await onClick();
        _actionButtons.Add(button);
        return button;
    }

    private static DataGridView MakeGrid() => new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false,
        AutoGenerateColumns = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        RowHeadersVisible = false,
        BackgroundColor = SystemColors.Window,
    };

    private static void AddColumn(DataGridView grid, string header, string property, float weight) =>
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = header, DataPropertyName = property, FillWeight = weight });

    // ---------- busy / errors ----------

    /// <summary>
    /// Runs async work with the "Loading" status and disabled buttons. The UI thread is never blocked: every await
    /// hands the thread back to Windows, and the code after the await resumes on the UI thread again.
    /// </summary>
    private async Task RunBusyAsync(string message, Func<Task> work)
    {
        if (_busy) return; // ignore a second click while a call is running
        SetBusy(true, message);
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            ShowError("Something went wrong: " + ex.Message);
        }
        finally
        {
            if (!IsDisposed) SetBusy(false, null);
        }
    }

    private void SetBusy(bool busy, string? message)
    {
        _busy = busy;
        foreach (var b in _actionButtons) b.Enabled = !busy;
        _progress.Visible = busy;
        UseWaitCursor = busy;
        if (busy)
        {
            _busyMessage = message ?? "Working...";
            _status.Text = _busyMessage;
        }
        else if (_status.Text == _busyMessage)
        {
            // Nothing replaced the "loading" text with a result, so do not leave it stuck on screen
            _status.Text = "Ready";
        }
    }

    private void ShowError(string text) =>
        MessageBox.Show(this, text, "SecureVault", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private void Info(string text) =>
        MessageBox.Show(this, text, "SecureVault", MessageBoxButtons.OK, MessageBoxIcon.Information);

    /// <summary>Shows the error of a failed call. A 401 is skipped because OnSessionExpired already handles it.</summary>
    private void ShowFailure<T>(ApiResult<T> result)
    {
        if (result.StatusCode != 401) ShowError(result.Error ?? "Something went wrong.");
    }

    // ---------- loading ----------

    private async Task LoadAllAsync()
    {
        await LoadVaultAsync();
        if (_canRequest) await LoadMineAsync();
        if (_canApprove) await LoadPendingAsync();
    }

    private async Task LoadVaultAsync()
    {
        var result = await _api.GetCredentialsAsync();
        if (!result.Success) { _status.Text = "Could not load credentials."; ShowFailure(result); return; }
        _vaultGrid.DataSource = result.Data!.Select(c => new CredentialRow(c)).ToList();
        _status.Text = $"{result.Data!.Count} credential(s) loaded.";
    }

    private async Task LoadMineAsync()
    {
        var result = await _api.GetMyRequestsAsync();
        if (!result.Success) { _status.Text = "Could not load your requests."; ShowFailure(result); return; }
        _mineGrid.DataSource = result.Data!.Select(r => new RequestRow(r)).ToList();
        _status.Text = $"{result.Data!.Count} request(s) of yours loaded.";
    }

    private async Task LoadPendingAsync()
    {
        var result = await _api.GetPendingAsync();
        if (!result.Success) { _status.Text = "Could not load pending requests."; ShowFailure(result); return; }
        _pendingGrid.DataSource = result.Data!.Select(r => new RequestRow(r)).ToList();
        _status.Text = $"{result.Data!.Count} pending request(s).";
    }

    // ---------- actions ----------

    private async Task RequestAccessAsync()
    {
        if (_vaultGrid.CurrentRow?.DataBoundItem is not CredentialRow credential)
        {
            Info("Select a credential first.");
            return;
        }

        using var dialog = new RequestAccessDialog(credential.Name);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        ApiResult<AccessRequestItem>? result = null;
        await RunBusyAsync("Sending request...", async () =>
        {
            result = await _api.RequestAccessAsync(credential.Id, dialog.Reason, dialog.Minutes);
            if (result.Success) await LoadMineAsync();
        });

        if (result is null) return;
        if (result.Success) Info("Request sent. An approver must approve it before you can reveal the password.");
        else ShowFailure(result);
    }

    private async Task RevealAsync()
    {
        if (_vaultGrid.CurrentRow?.DataBoundItem is not CredentialRow credential)
        {
            Info("Select a credential first.");
            return;
        }

        ApiResult<RevealResult>? result = null;
        await RunBusyAsync("Fetching password...", async () => result = await _api.RevealAsync(credential.Id));
        if (result is null) return;

        if (result.Success)
        {
            var data = result.Data!;
            using var dialog = new RevealDialog(data.Name, data.TargetSystem, data.AccountUsername, data.Password);
            dialog.ShowDialog(this);
        }
        else if (result.StatusCode == 403)
        {
            MessageBox.Show(this,
                $"Access denied for \"{credential.Name}\".\n\n" +
                "You need an approved access request that has not expired yet (or the Admin role).\n" +
                "Use \"Request access\" and wait for an approver.",
                "Access denied", MessageBoxButtons.OK, MessageBoxIcon.Stop);
        }
        else if (result.StatusCode == 404)
        {
            ShowError("That credential no longer exists. The list will be refreshed.");
            await RunBusyAsync("Loading credentials...", LoadVaultAsync);
        }
        else ShowFailure(result);
    }

    private async Task DecideAsync(bool approve)
    {
        if (_pendingGrid.CurrentRow?.DataBoundItem is not RequestRow request)
        {
            Info("Select a request first.");
            return;
        }

        // The server enforces this too. Checking here just saves a round trip and gives a clearer message.
        if (string.Equals(request.RequestedBy, _api.Username, StringComparison.OrdinalIgnoreCase))
        {
            Info("You cannot approve or reject your own request. Another approver or admin must do it.");
            return;
        }

        var verb = approve ? "Approve" : "Reject";
        var answer = MessageBox.Show(this,
            $"{verb} the request from {request.RequestedBy} for \"{request.CredentialName}\" ({request.Minutes} min)?\n\nReason: {request.Reason}",
            $"{verb} request", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;

        ApiResult<AccessRequestItem>? result = null;
        await RunBusyAsync($"{verb.TrimEnd('e')}ing request...", async () =>
        {
            result = approve ? await _api.ApproveAsync(request.Id) : await _api.RejectAsync(request.Id);
            await LoadPendingAsync(); // refresh in every case: if it failed, someone else probably decided it already
        });

        if (result is null) return;
        if (result.Success) _status.Text = $"Request {request.Id} {(approve ? "approved" : "rejected")}.";
        else ShowFailure(result);
    }

    // ---------- session ----------

    /// <summary>
    /// The ApiClient can raise this on a thread-pool thread (it uses ConfigureAwait(false)).
    /// Windows controls may only be touched from the UI thread, so we hop over with BeginInvoke.
    /// </summary>
    private void OnSessionExpired()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(OnSessionExpired)); // queue it on the UI thread and return immediately
            return;
        }
        if (_ending) return;
        _ending = true;

        MessageBox.Show(this, "Your session has expired. Please log in again.", "Session expired",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
        LoggedOut = true;
        Close();
    }
}
