using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static partial class Program
{
    public const string Version = "0.1.17";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--self-test") return SelfTest(args[1]);
        bool created;
        using (Mutex mutex = new Mutex(true, @"Local\KeyMacro.1", out created))
        {
            if (!created)
            {
                MessageBox.Show("按键精灵录制已经在运行，请查看已打开的窗口。", "KeyMacro");
                return 1;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
        return 0;
    }
}
