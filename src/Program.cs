using System;
using System.Threading;
using System.Windows.Forms;

namespace ZapretManager
{
    internal static class Program
    {
        const string SingleInstanceMutexName = "Local\\ZapretManager_SingleInstance_v2";
        const string WakeupEventName = "Local\\ZapretManager_WakeupEvent_v2";

        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length == 2 && args[0] == "--export-ico")
            {
                AppIcons.ExportMultiSizeIco(args[1]);
                using (var bmp = AppIcons.GetBrandBitmap(256))
                    bmp.Save(System.IO.Path.ChangeExtension(args[1], ".png"), System.Drawing.Imaging.ImageFormat.Png);
                return;
            }

            bool createdNew;
            using (Mutex singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        EventWaitHandle existingWake;
                        if (EventWaitHandle.TryOpenExisting(WakeupEventName, out existingWake))
                        {
                            using (existingWake)
                                existingWake.Set();
                        }
                    }
                    catch { }
                    return;
                }

                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    Log.Write("Ошибка интерфейса: " + e.Exception.Message, LogKind.Err);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    Exception ex = e.ExceptionObject as Exception;
                    Log.Write("Критическая ошибка: " + (ex != null ? ex.ToString() : Convert.ToString(e.ExceptionObject)), LogKind.Err);
                };
                Log.Write("Старт процесса, аргументы: [" + string.Join(" ", args) + "]", LogKind.Info);

                EventWaitHandle wakeEvent = null;
                RegisteredWaitHandle wakeReg = null;
                try
                {
                    Theme.LoadSaved();
                    bool startInTray = Array.IndexOf(args, "--tray") >= 0;
                    StartupBootResult bootResult = null;

                    if (!startInTray)
                    {
                        using (StartupSplashForm splash = new StartupSplashForm())
                        {
                            splash.ShowDialog();
                            bootResult = splash.Result;
                        }
                        if (bootResult != null && bootResult.UpdateStagedRestartRequired)
                        {
                            Log.Write("Автообновление подготовлено при запуске, завершение процесса для перезапуска.", LogKind.Ok);
                            return;
                        }
                    }

                    MainForm form = new MainForm(args, bootResult);
                    try
                    {
                        wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeupEventName);
                        wakeReg = ThreadPool.RegisterWaitForSingleObject(
                            wakeEvent,
                            delegate(object state, bool timedOut)
                            {
                                if (timedOut || form.IsDisposed) return;
                                try
                                {
                                    if (form.IsHandleCreated)
                                        form.BeginInvoke(new Action(form.ShowFromTray));
                                }
                                catch { }
                            },
                            null,
                            -1,
                            false);
                    }
                    catch { }

                    if (startInTray)
                        form.PrepareStartInTray();
                    Application.Run(form);
                    Log.Write("Процесс завершён нормально.", LogKind.Info);
                }
                catch (Exception ex)
                {
                    Log.Write("Окно не создано: " + ex, LogKind.Err);
                    MessageBox.Show("Не удалось запустить Zapret Manager:\n\n" + ex.Message +
                        "\n\nПодробности: " + Zapret.LogFile, "Zapret Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    try { if (wakeReg != null) wakeReg.Unregister(null); } catch { }
                    try { if (wakeEvent != null) wakeEvent.Dispose(); } catch { }
                    try { singleInstanceMutex.ReleaseMutex(); } catch { }
                }
            }
        }
    }
}
