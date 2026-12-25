using System;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Mouse Double Click Fix")]
[assembly: AssemblyProduct("Mouse Double Click Fix")]
[assembly: AssemblyVersion("1.2.0.0")]

namespace MouseDoubleClickFix
{
    static class Program
    {
        static readonly Icon on = MainForm.MakeIcon(Brushes.LimeGreen), off = MainForm.MakeIcon(Brushes.Gray), failed = MainForm.MakeIcon(Brushes.Red);

        // Green = filtering, grey = off or paused for a game, red = the hook failed.
        internal static void UpdateTray(NotifyIcon tray, MainForm form)
        {
            tray.Icon = form.FilterFailed ? failed : form.FilterOn ? on : off;
            tray.Text = TrayText.Fit(form.StatusText);
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            using (Mutex mutex = new Mutex(true, @"Local\MouseDoubleClickFix", out first))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MouseDoubleClickFix.Show"))
            {
                if (!first) { show.Set(); return; }   // already running: bring its window up
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                Settings settings = new Settings(Settings.DefaultFolder);
                settings.Load();
                if (Settings.AutoStart) Settings.AutoStart = true;   // refresh the path if the exe was moved
                MainForm form = new MainForm(settings);
                form.Start();

                Action open = delegate { form.Show(); form.WindowState = FormWindowState.Normal; form.Activate(); };
                ContextMenuStrip menu = new ContextMenuStrip();
                menu.Items.Add("Open", null, delegate { open(); });
                menu.Items.Add("Exit", null, delegate { Application.Exit(); });
                using (NotifyIcon tray = new NotifyIcon { ContextMenuStrip = menu })
                {
                    UpdateTray(tray, form);
                    form.StateChanged += delegate { UpdateTray(tray, form); };
                    tray.Visible = true;
                    tray.DoubleClick += delegate { open(); };
                    ThreadPool.RegisterWaitForSingleObject(show, delegate { form.BeginInvoke((MethodInvoker)delegate { open(); }); }, null, -1, false);
                    if (Array.IndexOf(args, "--tray") < 0) open();
                    Application.Run();
                    form.Shutdown();
                    tray.Visible = false;
                }
                GC.KeepAlive(mutex);
            }
        }
    }
}
