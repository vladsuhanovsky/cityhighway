using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("ViaTopia · Диспетчерская")]
[assembly: AssemblyProduct("ViaTopia Dispatcher")]
[assembly: AssemblyVersion("1.0.0.0")]

internal sealed class Dispatcher : Form
{
    const string Origin = "https://dispatcher.viatopia.invalid/";
    static readonly Assembly Assets = Assembly.GetExecutingAssembly();
    static readonly string Scope = ReadScope();
    static readonly bool Demo = Scope == "demo";
    static CoreWebView2Environment engine;
    static bool smoke;
    static int result;
    readonly WebView2 view = new WebView2();
    readonly bool timerPage;
    Dispatcher timerWindow;

    static string ReadScope()
    {
        using (var reader = new StreamReader(Assets.GetManifestResourceStream("scope.txt")))
            return reader.ReadToEnd().Trim();
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        smoke = args.Length == 1 && args[0] == "--smoke";
        if (args.Length == 1 && args[0] == "--shortcut") return Shortcut();
        if (args.Length > 0 && !smoke) return 2;
        result = smoke ? 10 : 0;
        using (var window = new Dispatcher(false))
        using (var deadline = new Timer { Interval = 30000 })
        {
            deadline.Tick += delegate { deadline.Stop(); result = 11; Application.Exit(); };
            if (smoke) deadline.Start();
            Application.Run(window);
        }
        return result;
    }

    static int Shortcut()
    {
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "ViaTopia - " + (Demo ? "Dispatcher Demo" : "Dispatcher " + Scope.Substring(0,8)) + ".lnk");
            if (File.Exists(path) && MessageBox.Show("Заменить существующий ярлык?", "ViaTopia",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 0;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(path);
            link.TargetPath = Application.ExecutablePath;
            link.WorkingDirectory = Application.StartupPath;
            link.Save();
            MessageBox.Show("Ярлык создан на рабочем столе.", "ViaTopia");
            return 0;
        }
        catch { MessageBox.Show("Не удалось создать ярлык.", "ViaTopia"); return 1; }
    }

    Dispatcher(bool timer)
    {
        timerPage = timer;
        Text = "ViaTopia · " + (timer ? "Репетиция переноса" : "Диспетчерская") +
            (Demo ? " · Демо" : " · Стенд");
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(11,21,37);
        MinimumSize = new Size(540,480);
        var bounds = Screen.PrimaryScreen.WorkingArea;
        Size = new Size(Math.Min(timer ? 1060 : 1400,bounds.Width), Math.Min(890,bounds.Height));
        if (smoke) { Opacity = 0; ShowInTaskbar = false; }
        view.DefaultBackgroundColor = BackColor;
        view.Dock = DockStyle.Fill;
        Controls.Add(view);
        Shown += Start;
    }

    async void Start(object sender, EventArgs e)
    {
        try
        {
            if (engine == null)
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ViaTopia","Dispatcher",Scope);
                engine = await CoreWebView2Environment.CreateAsync(null, folder);
            }
            if (IsDisposed) return;
            await view.EnsureCoreWebView2Async(engine);
            if (IsDisposed) return;
            var web = view.CoreWebView2;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.IsWebMessageEnabled = false;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.IsPasswordAutosaveEnabled = false;
            web.Settings.IsGeneralAutofillEnabled = false;
            web.Settings.IsStatusBarEnabled = false;
            string file = timerPage ? "drill.html" : "index.html";
            string address = Origin + file;
            web.AddWebResourceRequestedFilter(Origin + "*", CoreWebView2WebResourceContext.All);
            web.WebResourceRequested += delegate(object s, CoreWebView2WebResourceRequestedEventArgs a)
            {
                bool allowed = a.Request.Uri == address && a.Request.Method == "GET";
                a.Response = engine.CreateWebResourceResponse(
                    allowed ? Assets.GetManifestResourceStream(file) : Stream.Null,
                    allowed ? 200 : 404, allowed ? "OK" : "Not Found",
                    "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
            };
            web.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs a)
            {
                if (a.Uri != address) a.Cancel = true;
            };
            web.PermissionRequested += delegate(object s, CoreWebView2PermissionRequestedEventArgs a)
            {
                a.State = CoreWebView2PermissionState.Deny;
            };
            web.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs a)
            {
                a.Handled = true;
                if (!timerPage && a.Uri == Origin+"drill.html" && a.IsUserInitiated) OpenTimer();
            };
            web.DownloadStarting += delegate(object s, CoreWebView2DownloadStartingEventArgs a)
            {
                if (!timerPage || !a.DownloadOperation.Uri.StartsWith("blob:"+Origin, StringComparison.Ordinal))
                    a.Cancel = true;
            };
            web.NavigationCompleted += Loaded;
            web.Navigate(address);
        }
        catch (Exception) { Fail(); }
    }

    void OpenTimer()
    {
        if (timerWindow == null || timerWindow.IsDisposed)
        {
            timerWindow = new Dispatcher(true);
            timerWindow.Show(this);
        }
        else
        {
            if (timerWindow.WindowState == FormWindowState.Minimized) timerWindow.WindowState = FormWindowState.Normal;
            timerWindow.Activate();
        }
    }

    async void Loaded(object sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (IsDisposed) return;
        if (!e.IsSuccess) { Fail(); return; }
        if (!smoke) return;
        try
        {
            string test = timerPage ? "document.querySelectorAll('#bars li').length===6" :
                Demo ? "(()=>{const f=document.querySelector('#filter');" +
                    "const check=(v,n)=>{f.value=v;f.dispatchEvent(new Event('change'));" +
                    "return document.querySelectorAll('#rows tr').length===n&&!document.querySelector('#kind')};" +
                    "if(!check('guest',3))return false;" +
                    "document.querySelector('#guestDiff button').click();" +
                    "if(document.querySelector('#guestBaseline').hidden)return false;" +
                    "document.querySelector('#guestClear').click();" +
                    "return document.querySelector('#guestBaseline').hidden&&check('legacy',1)&&check('versioned',2)})()" :
                "!document.querySelector('#login').hidden && document.querySelector('#workspace').hidden";
            if (await view.CoreWebView2.ExecuteScriptAsync(test) != "true") { Fail(); return; }
            if (Demo && !timerPage)
            {
                // A second WebView task runs after the demo's resolved status promises.
                await view.CoreWebView2.ExecuteScriptAsync(
                    "document.querySelector('#example').value='guest';document.querySelector('#writeBadge').click()");
                string check = "(()=>{const report=JSON.parse(document.querySelector('#stageCodes').value);" +
                    "document.querySelector('#clientSample').click();" +
                    "if(!document.querySelector('#clientResult .warn')||!document.querySelector('#clientResult .good'))return false;" +
                    "return report.demo===true&&report.guest==='disabled'&&report.sync==='ok'&&" +
                    "document.querySelector('#stageVerdict').classList.contains('bad')&&" +
                    "document.querySelectorAll('#stageServices>div').length===4})()";
                if (await view.CoreWebView2.ExecuteScriptAsync(check) != "true") { Fail(); return; }
            }
            if (!timerPage) OpenTimer();
            else { result = 0; Application.Exit(); }
        }
        catch (Exception) { Fail(); }
    }

    void Fail()
    {
        if (IsDisposed) return;
        result = 1;
        if (!smoke) MessageBox.Show(this,
            "Не удалось открыть приложение. Проверьте установку Microsoft Edge WebView2 Runtime и распакуйте архив целиком.",
            "ViaTopia", MessageBoxButtons.OK, MessageBoxIcon.Error);
        if (smoke) Application.Exit(); else Close();
    }
}
