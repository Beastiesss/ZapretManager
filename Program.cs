using System;
using System.Threading;
using System.Windows.Forms;

namespace ZapretManager
{
    internal static class Program
    {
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
            try
            {
                Theme.LoadSaved();
                bool startInTray = Array.IndexOf(args, "--tray") >= 0;
                bool runAutoSelect = false;

                if (!startInTray && Theme.IsFirstRun())
                {
                    using (FirstRunWizard wiz = new FirstRunWizard(Zapret.HasActiveVersion))
                    {
                        if (wiz.ShowDialog() == DialogResult.OK)
                            runAutoSelect = wiz.RunSmartAutoSelect;
                        else
                            Theme.MarkFirstRunCompleted();
                    }
                }

                MainForm form = new MainForm(args, runAutoSelect);
                if (startInTray)
                    form.HideToTray();
                Application.Run(form);
                Log.Write("Процесс завершён нормально.", LogKind.Info);
            }
            catch (Exception ex)
            {
                Log.Write("Окно не создано: " + ex, LogKind.Err);
                MessageBox.Show("Не удалось запустить Zapret Manager:\n\n" + ex.Message +
                    "\n\nПодробности: " + Zapret.LogFile, "Zapret Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
