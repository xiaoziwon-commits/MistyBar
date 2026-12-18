using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace MistyBar {
    public static class Program {
        [STAThread]
        public static void Main(string[] args) {
            try {
                bool createdNew;
                using (var mutex = new Mutex(true, "MistyBar_SingleInstance_Mutex", out createdNew)) {
                    if (!createdNew) return;
                    var config = AppConfig.Load();
                    I18n.Apply(config.Language);

                    var app = new Application();
                    app.DispatcherUnhandledException += (s, ex) => {
                        try {
                            Directory.CreateDirectory(AppConfig.DataDir);
                            File.WriteAllText(AppConfig.ErrorLog, ex.Exception.ToString());
                        } catch { }
                        ex.Handled = true;
                    };
                    app.Run(new CapsuleWindow(config));
                }
            } catch (Exception ex) {
                try {
                    Directory.CreateDirectory(AppConfig.DataDir);
                    File.WriteAllText(AppConfig.ErrorLog, ex.ToString());
                } catch { }
            }
        }
    }
}
