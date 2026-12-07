using SecureVault.WinForms.Api;
using SecureVault.WinForms.Forms;

namespace SecureVault.WinForms;

static class Program
{
    [STAThread] // WinForms (COM, clipboard, dialogs) needs a single-threaded apartment for the UI thread
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        // Safety net: an unexpected error in any event handler shows a message instead of crashing the app
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show("Unexpected error: " + e.Exception.Message, "SecureVault", MessageBoxButtons.OK, MessageBoxIcon.Error);

        Uri baseUrl;
        try
        {
            baseUrl = AppSettings.LoadApiBaseUrl();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "SecureVault - configuration problem", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        using var api = new ApiClient(baseUrl);

        // Login -> main window -> (logout or expired session) -> back to login. Closing either window exits.
        while (true)
        {
            using (var login = new LoginForm(api))
            {
                if (login.ShowDialog() != DialogResult.OK) return;
            }

            using var main = new MainForm(api);
            Application.Run(main);

            if (!main.LoggedOut) return;
            api.Logout();
        }
    }
}
