using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

[assembly: AssemblyTitle("DeskShelf 桌面收纳")]
[assembly: AssemblyVersion("1.18.0.0")]
namespace DeskShelf
{
    public static class Program
    {
        internal static Store Store;
        internal static ShelfState State;
        internal static EventWaitHandle Wake;
        internal static bool Qa;
        internal static bool Background;
        internal static string CollectionRoot { get { return Path.Combine(Qa ? Store.Root : AppDomain.CurrentDomain.BaseDirectory, "收纳文件"); } }
        [STAThread] public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--self-test") return Tests.Run(args.Length > 1 ? args[1] : "qa");
            bool uiTest = args.Length > 0 && args[0] == "--ui-test";
            Qa = args.Contains("--qa") || uiTest;
            Background = args.Contains("--background") && !args.Contains("--show-window");
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskShelf");
            int index = Array.IndexOf(args, "--data-dir"); if (index >= 0 && index + 1 < args.Length) root = Path.GetFullPath(args[index + 1]);
            if (uiTest) root = Path.Combine(Path.GetFullPath(args[1]), "ui-" + Guid.NewGuid().ToString("N"));
            root=Store.CanonicalRoot(root);
            string key;
            using (var hash = SHA256.Create()) key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(root.ToUpperInvariant()))).Replace("-", "").Substring(0, 20);
            bool first;
            using (var mutex = new Mutex(true, "Local\\DeskShelf-" + key, out first))
            using (Wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DeskShelf-Wake-" + key))
            {
                if (!first) { Wake.Set(); return 0; }
                try
                {
                    Store = new Store(root); State = Store.Load(); if (Qa || !Background) State.Desktop = false;
                    string exitRequest = Path.Combine(Store.Root, "exit.request"); if (File.Exists(exitRequest)) File.Delete(exitRequest);
                    if (Background && !Qa && State.StartOnSecondaryOnly) { int wait = DisplayPlacement.WaitForSecondary(State.SecondaryDeviceName, Wake, Store.Root); if (wait < 0) return 0; if (wait == 0) Background = false; }
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    DesktopUi.Install(app);
                    app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                    {
                        try { File.AppendAllText(Path.Combine(root, "error.log"), DateTime.Now + " " + e.Exception + Environment.NewLine); } catch { }
                        if (!uiTest) MessageBox.Show("操作未完成：" + e.Exception.Message, "DeskShelf", MessageBoxButton.OK, MessageBoxImage.Information); e.Handled = true;
                    };
                    var main = new ShelfApp();
                    app.SessionEnding += delegate { main.EndSession(); };
                    app.Startup += async delegate { main.Start(); if (uiTest) await UiTests.Run(main, Path.GetFullPath(args[1])); };
                    app.Run(); return uiTest ? UiTests.ExitCode : 0;
                }
                catch (Exception e) { MessageBox.Show(e.Message, "DeskShelf 无法启动", MessageBoxButton.OK, MessageBoxImage.Error); return 1; }
            }
        }
        public static Window LoadWindow(string name)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DeskShelf." + name)) return (Window)XamlReader.Load(stream);
        }
        public static void Open(string path)
        { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
    }
}
