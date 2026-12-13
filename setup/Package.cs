using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace DuperyCasebook
{
    [DataContract]
    internal sealed class Stamp
    {
        [DataMember] public int build = Package.Build;
        [DataMember] public string gameVersion = Package.Game;
        [DataMember] public string original = Package.Original;
        [DataMember] public string patched;
        [DataMember] public string helper;
        [DataMember] public string casebook = Package.Version;

        public byte[] Bytes()
        {
            using var output = new MemoryStream();
            new DataContractJsonSerializer(typeof(Stamp)).WriteObject(output,this);
            return output.ToArray();
        }

        public static Stamp Read(byte[] bytes)
        {
            if (bytes == null) return null;
            if (bytes.Length <= 65536)
            {
                try
                {
                    var stamp = (Stamp)new DataContractJsonSerializer(typeof(Stamp)).ReadObject(new MemoryStream(bytes));
                    if (stamp != null && stamp.original == Package.Original && stamp.build == Package.Build &&
                        Regex.IsMatch(stamp.patched ?? "", @"\A[A-F0-9]{64}\z") &&
                        Regex.IsMatch(stamp.helper ?? "", @"\A[A-F0-9]{64}\z")) return stamp;
                }
                catch (SerializationException) { }
            }
            throw new InvalidDataException("安装清单损坏或版本不符，请保留备份并检查游戏文件。");
        }
    }

    internal sealed class Package
    {
        public const string Version = "1.0.0", Game = "1.0.17";
        public const int Build = 27293185;
        public const string Original = "0F69CB365C8501CE719C31F00F572F834435816394F7B316F7831B7C1A58CE92";
        const string Legacy = "1B6C68C7D3BB29169455FC8BA225A1164373A8A7C91940517459D21FEFCACFBC";
        const string CurrentPatch = "44EBD5CDEE51A70B1B8DD61D8FA0C7559CEE0CF875BE891F62F74CF13B47CF2E";
        static readonly string[] PreviousPatches = {
            CurrentPatch,
            "8ACE22A6246A6CC3255BC6437C871B5DFFEE746CBB70C58FC3BE00138741E2F1",
            "2AA38269C9EBB9510507AD0CC9934E044F4B75301626BEFFB12E7A366D2FECB0"
        };

        public static byte[] Resource(string name)
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (s == null) throw new InvalidDataException("安装器缺少组件，请重新下载完整发布包。");
            using var output = new MemoryStream();
            s.CopyTo(output);
            return output.ToArray();
        }
        public static string Hash(byte[] bytes)
        {
            if (bytes == null) return null;
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        }

        readonly string managed, target, helper, backup, marker;
        readonly Dictionary<string,byte[]> before = new Dictionary<string,byte[]>();
        readonly byte[] originalBytes, mod;
        public readonly bool Installed, Removable, Repair;
        public string State => Installed ? "已安装" : Repair ? "可更新或修复" : "可安装";
        public string Detail => Installed ? "启动游戏，进入案件后按 H 打开案卷。" :
            Repair ? "检测到旧版或残留文件。重新安装可恢复当前版本。" : "已核对游戏版本。首次安装会自动备份原文件。";

        static byte[] Read(string file)
        {
            if (Directory.Exists(file)) throw new IOException("文件位置被目录占用，已停止。");
            if (!File.Exists(file)) return null;
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("目标文件是链接，已停止以保护原文件。");
            return File.ReadAllBytes(file);
        }
        byte[] Capture(string path) => before[path] = Read(path);

        public Package(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new DirectoryNotFoundException("请选择包含 Dupery.exe 的游戏目录。");
            path = Path.GetFullPath(path);
            managed = Path.Combine(path,"Dupery_Data","Managed");
            target = Path.Combine(managed,"Assembly-CSharp.dll");
            helper = Path.Combine(managed,"DuperyHistoryMod.dll");
            backup = target + ".dupery-history-" + Build + ".original";
            marker = Path.Combine(managed,"DuperyHistoryMod.install.json");
            if (!File.Exists(Path.Combine(path,"Dupery.exe")) || !File.Exists(target))
                throw new DirectoryNotFoundException("请选择包含 Dupery.exe 和 Dupery_Data 的游戏目录。");
            var live = Capture(target);
            var saved = Capture(backup);
            var stamp = Stamp.Read(Capture(marker));
            var patchHash = Hash(live);
            var helperHash = Hash(Capture(helper));
            mod = Resource("Casebook.Mod");
            var modHash = Hash(mod);

            if (patchHash != Original && (stamp?.patched != patchHash || !PreviousPatches.Contains(patchHash)))
                throw new InvalidDataException("游戏版本不受支持或已有其他补丁。仅支持 Steam 1.0.17（27293185），不会覆盖现有文件。");
            if (saved != null && Hash(saved) != Original)
                throw new InvalidDataException("原版备份校验失败。请先保存现有文件并检查游戏完整性。");
            if (patchHash != Original && saved == null)
                throw new InvalidDataException("原版备份丢失，请通过 Steam 验证游戏文件后重试。");
            if (helperHash != null && helperHash != modHash && helperHash != stamp?.helper && helperHash != Legacy)
                throw new InvalidDataException("已有来源不明的同名模组文件。为避免覆盖，请先核实该文件。");
            if (helperHash == Legacy)
            {
                var copy = Capture(helper + ".legacy-1B6C68C7");
                if (copy != null && Hash(copy) != Legacy)
                    throw new InvalidDataException("旧版模组备份校验失败，已停止。");
            }
            originalBytes = saved ?? live;
            Installed = patchHash == CurrentPatch && helperHash == modHash && stamp?.helper == modHash;
            Removable = stamp != null || helperHash == modHash;
            Repair = !Installed && (Removable || helperHash == Legacy);
        }

        static void RequireClosed()
        {
            var games = Process.GetProcessesByName("Dupery");
            foreach (var game in games) game.Dispose();
            if (games.Length != 0) throw new InvalidOperationException("请完全退出侦探杀后再操作。");
        }

        // Each replacement is atomic on the target volume. Undo only the bytes
        // this transaction wrote, never a file changed by another program.
        static void Replace(string path, byte[] expected, byte[] next)
        {
            var stage = path+"."+Guid.NewGuid().ToString("N")+".stage";
            try
            {
                if (next != null)
                {
                    using (var file = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        file.Write(next,0,next.Length);
                        file.Flush(true);
                    }
                    if (Hash(Read(stage)) != Hash(next)) throw new IOException("临时文件校验失败。");
                }
                if (Hash(Read(path)) != Hash(expected)) throw new IOException("文件已被其他程序修改，请刷新后重试。");
                if (next == null) File.Delete(path);
                else if (expected == null) File.Move(stage,path);
                else File.Replace(stage,path,null);
            }
            finally { if (File.Exists(stage)) File.Delete(stage); }
        }

        public static string Run(string path, bool install)
        {
            using var guard = new Mutex(false,@"Local\DuperyCasebook.Install.3845070");
            try
            {
                if (!guard.WaitOne(0)) throw new IOException("另一个安装器正在处理，请稍后再试。");
            }
            catch (AbandonedMutexException) { }
            try
            {
                RequireClosed();
                return new Package(path).Commit(install);
            }
            finally { guard.ReleaseMutex(); }
        }

        string Commit(bool install)
        {
            if (install && Installed) return "已安装，文件校验通过。";
            if (!install && !Removable) return "未安装当前模组，没有更改文件。";
            var plan = new List<KeyValuePair<string,byte[]>>();
            void Put(string file, byte[] bytes)
            {
                if (Hash(before[file]) != Hash(bytes)) plan.Add(new KeyValuePair<string,byte[]>(file,bytes));
            }
            if (install)
            {
                if (!File.Exists(Path.Combine(managed,"UnityEngine.CoreModule.dll")))
                    throw new InvalidDataException("游戏依赖缺失，请在 Steam 验证游戏文件完整性。");
                byte[] patched = GamePatch.Apply(originalBytes,mod,managed);
                var stamp = new Stamp { patched = Hash(patched), helper = Hash(mod) };
                if (stamp.patched != CurrentPatch)
                    throw new InvalidDataException("补丁输出校验不一致，未更改游戏。校验值 " + stamp.patched);
                Put(backup,originalBytes);
                if (Hash(before[helper]) == Legacy) Put(helper+".legacy-1B6C68C7",before[helper]);
                Put(helper,mod);
                Put(marker,stamp.Bytes());
                Put(target,patched);
            }
            else
            {
                Put(target,originalBytes);
                if (Hash(before[helper]) != Legacy) Put(helper,null);
                Put(marker,null);
            }
            var done = new Stack<KeyValuePair<string,byte[]>>();
            try
            {
                RequireClosed();
                foreach (var item in plan)
                {
                    Replace(item.Key,before[item.Key],item.Value);
                    done.Push(item);
                    if (Hash(Read(item.Key)) != Hash(item.Value)) throw new IOException("写入校验失败。");
                }
                foreach (var item in before)
                {
                    var change = plan.Find(p=>p.Key==item.Key);
                    var expected = change.Key==null ? item.Value : change.Value;
                    if (Hash(Read(item.Key))!=Hash(expected)) throw new IOException("操作期间文件发生变化。");
                }
            }
            catch (Exception failure)
            {
                var errors = new List<string>();
                foreach (var item in done)
                {
                    try { Replace(item.Key,item.Value,before[item.Key]); }
                    catch (Exception) { errors.Add(Path.GetFileName(item.Key)); }
                }
                if (errors.Count>0) throw new IOException("恢复未完成，请保留备份并检查 " + string.Join("、",errors),failure);
                throw;
            }
            return install ? "安装完成。进入案件后按 H 打开案卷。" : "已恢复原版。存档、案卷记录及原版备份已保留。";
        }
    }
}
