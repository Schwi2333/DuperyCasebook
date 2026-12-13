using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("侦探杀 · 案卷")]
[assembly: AssemblyProduct("Dupery Casebook")]
[assembly: AssemblyDescription("非官方案件记录 Mod 安装与卸载")]
[assembly: AssemblyVersion(DuperyCasebook.Package.Version+".0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace DuperyCasebook
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
            AppDomain.CurrentDomain.AssemblyResolve += (_,e) =>
                new AssemblyName(e.Name).Name == "Mono.Cecil" ? Assembly.Load(Package.Resource("Casebook.Cecil")) : null;
            try
            {
                if (args.Length!=0) return Command(args);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new SetupWindow());
                return 0;
            }
            catch (Exception e)
            {
                if (args.Length!=0) Print(Error(e));
                else MessageBox.Show(Error(e),"案卷安装器",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 1;
            }
        }

        internal static string Error(Exception e)
        {
            if (e is UnauthorizedAccessException) return "无法写入游戏目录。请检查文件权限或只读状态。";
            if (e is IOException && !(e is DirectoryNotFoundException))
                return "请确认游戏已退出、文件未被占用，且有足够磁盘空间。\n"+e.Message;
            return e.Message;
        }
        static void Print(string value)
        {
            using var writer = new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false));
            writer.WriteLine(value);
        }
        static int Command(string[] args)
        {
            string cmd=args[0];
            if (cmd!="--status" && cmd!="--install" && cmd!="--uninstall" ||
                (args.Length!=1 && !(args.Length==3 && (args[1]=="--game" || args[1]=="--steam"))))
                throw new ArgumentException("DuperyCasebook.exe --status|--install|--uninstall [--game DIR | --steam DIR]");
            string path;
            if (args.Length==3 && args[1]=="--game") path=Path.GetFullPath(args[2]);
            else
            {
                var paths=Steam.Find(args.Length==3?args[2]:null);
                if (paths.Count!=1) throw new ArgumentException("检测到 "+paths.Count+" 个游戏目录，请通过 --game 指定。");
                path=paths[0];
            }
            string result=cmd=="--status"?new Package(path).State:Package.Run(path,cmd=="--install");
            Print(path+Environment.NewLine+result);
            return 0;
        }
    }
}
