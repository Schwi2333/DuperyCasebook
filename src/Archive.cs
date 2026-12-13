using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DuperyHistoryMod
{
    // Unity's JsonUtility skipped List<Record> on the shipped Mono player. Do not
    // use it for these files. Data contracts work identically in tests and Mono.
    [DataContract]
    public sealed class Record
    {
        [DataMember(Order=1)] public int sequence;
        [DataMember(Order=2)] public int step;
        [DataMember(Order=3)] public int address;
        [DataMember(Order=4)] public int operationSource = -1;
        [DataMember(Order=5)] public string kind;
        [DataMember(Order=6)] public string text;
        [DataMember(Order=7, EmitDefaultValue=false)] public string before;
        [DataMember(Order=8, EmitDefaultValue=false)] public string source;
        [DataMember(Order=9, EmitDefaultValue=false)] public string related;
        [DataMember(Order=10, EmitDefaultValue=false)] public string leftFrom;
        [DataMember(Order=11, EmitDefaultValue=false)] public string leftTo;
        [DataMember(Order=12, EmitDefaultValue=false)] public string rightFrom;
        [DataMember(Order=13, EmitDefaultValue=false)] public string rightTo;
        [DataMember(Order=14)] public string time;
        [DataMember(Order=15, EmitDefaultValue=false)] public string effectKind;
    }

    [DataContract]
    public sealed class Archive
    {
        [DataMember(Order=1)] public int version = 3;
        [DataMember(Order=2)] public string id;
        [DataMember(Order=3)] public List<Record> records = new List<Record>();
    }

    public static partial class History
    {
        public static Archive Data { get; private set; }
        public static string Error { get; private set; } = "";
        public static string Notice { get; private set; } = "";
        public static string Folder { get { return Path.Combine(Application.persistentDataPath, "DuperyHistory"); } }
        public static int Revision { get; private set; }
        private static object activeCase;
        private static bool dirty, loading, settingUp, preserveOriginal, storageFailed;
        private static int actor = -1, step;
        private static readonly Dictionary<string, string> last = new Dictionary<string, string>();
        private static readonly Regex ValidId = new Regex(@"\A(?:[0-9a-f]{32}|[0-9a-f]{64})\z");
        private static DataContractJsonSerializer codec;
        private static DataContractJsonSerializer Codec
        {
            get { return codec ?? (codec = new DataContractJsonSerializer(typeof(Archive))); }
        }

        private static string OldSaveId(object save)
        {
            // Before v3 there may be no tag in an in-progress save. Only hash
            // the source save, and never write its hidden board to the journal.
            string scope = "";
            try { scope = Convert.ToString(Get(Get(GameType("Save.SaveHandler"), "instance"), "save_file_number")); }
            catch (Exception) { }
            try { scope += "/" + Convert.ToString(GameType("SteamHandler").GetMethod("getUser64BitID", Flags).Invoke(null, null)); }
            catch (Exception) { }
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(scope + "/" + JsonUtility.ToJson(save)))).Replace("-", "").ToLowerInvariant();
        }

        public static void Begin(object gameCase, bool fromSave)
        {
            try
            {
                object save = null;
                if (fromSave)
                {
                    object state = Get(GameType("GameHandler"), "State");
                    save = Get(Get(state, "current_case"), "value");
                }
                BeginCase(gameCase, save);
            }
            catch (Exception e) { Warn(e); BeginCase(gameCase, null); }
        }

        public static void BeginCase(object gameCase, object save)
        {
            Flush();
            activeCase = gameCase;
            Data = null;
            actor = -1;
            loading = save != null;
            settingUp = true;
            ResetAction();
            ResetObservations();
            try
            {
                string id = Get(save, "dupery_history_id") as string;
                bool untagged = save != null && !ValidId.IsMatch(id ?? "");
                if (untagged) id = OldSaveId(save);
                if (id == null) id = Guid.NewGuid().ToString("N");
                OpenArchive(id);
                // The same old, untagged save can be imported again after a
                // completed play-through. Its baseline stops at step zero.
                int checkpoint = untagged ? Data.records.FindIndex(r => r.step > 0) : Convert.ToInt32(Get(save, "dupery_history_cursor"));
                if (checkpoint > 0 && checkpoint < Data.records.Count &&
                    Data.records.FindIndex(checkpoint, r => IsOperation(r) || r.kind == "结案" || r.kind == "真相" || r.kind == "结算已揭晓真相") >= 0)
                {
                    // An earlier save must not inherit later deductions or truth.
                    Data = new Archive { id = Guid.NewGuid().ToString("N"), records = Data.records.GetRange(0, checkpoint) };
                    preserveOriginal = false;
                    Reindex();
                    dirty = true;
                }
                if (loading && Notice.Length == 0 && Data.records.Exists(r => r.kind == "读档"))
                    Notice = "记录始于中途读档";
                if (!untagged && checkpoint > Data.records.Count && Data.records.Count > 0)
                    Notice = "部分记录缺失，已接续当前局面";
                if (loading && Data.records.Count == 0)
                {
                    Notice = "从此次读档开始记录";
                    Add(-1, "读档", Notice);
                }
            }
            catch (Exception e)
            {
                Warn(e);
                Data = new Archive { id = Guid.NewGuid().ToString("N") };
                Reindex();
                Notice = "旧记录暂时无法读取";
            }
        }

        private static Archive ReadArchive(string path, string id)
        {
            Archive a;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                a = (Archive)Codec.ReadObject(stream);
            if (a == null || a.id != id || (a.version != 2 && a.version != 3)) throw new InvalidDataException("Archive ID or version mismatch");
            if (a.records == null) throw new InvalidDataException("Missing records");
            int previousStep = 0;
            for (int i = 0; i < a.records.Count; ++i)
            {
                var r = a.records[i];
                if (r == null || r.sequence != i + 1 || string.IsNullOrEmpty(r.kind) || r.text == null || (a.version >= 3 && r.step < previousStep))
                    throw new InvalidDataException("Invalid history entry " + (i + 1));
                if (a.version == 2)
                {
                    if (IsOperation(r)) ++previousStep;
                    r.step = previousStep;
                }
                previousStep = r.step;
            }
            return a;
        }

        public static void OpenArchive(string id)
        {
            if (!ValidId.IsMatch(id ?? "")) throw new ArgumentException("Invalid archive ID");
            string path = Path.Combine(Folder, id + ".json");
            Data = null;
            Notice = Error = "";
            dirty = preserveOriginal = storageFailed = false;
            foreach (string candidate in new[] { path, path + ".bak" })
            {
                if (!File.Exists(candidate)) continue;
                try
                {
                    Data = ReadArchive(candidate, id);
                    if (candidate != path)
                    {
                        Notice = "已从备份恢复";
                        dirty = true;
                    }
                    if (Data.version == 2 || candidate != path) preserveOriginal = File.Exists(path);
                    Data.version = 3;
                    break;
                }
                catch (Exception e)
                {
                    preserveOriginal = true;
                    Debug.LogWarning("[DuperyHistory] " + Path.GetFileName(candidate) + " " + e.Message);
                }
            }
            if (Data == null) Data = new Archive { id = id };
            // The next successful write keeps an unreadable/v2 original separately.
            Reindex();
        }

        private static void Reindex()
        {
            step = 0;
            last.Clear();
            foreach (Record r in Data.records)
            {
                last[r.address + "/" + r.kind] = r.text;
                step = r.step;
            }
            ++Revision;
        }

        public static void Save()
        {
            if (Data == null) return;
            try
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, Data.id + ".json"), temp = path + ".tmp";
                using (var stream = File.Create(temp)) Codec.WriteObject(stream, Data);
                var check = ReadArchive(temp, Data.id);
                if (check.records.Count != Data.records.Count) throw new InvalidDataException("History count mismatch");
                if (File.Exists(path))
                {
                    string backup = preserveOriginal ? path + ".original-" + DateTime.UtcNow.Ticks : path + ".bak";
                    File.Replace(temp, path, backup);
                }
                else File.Move(temp, path);
                if (storageFailed) { ++Revision; Error = ""; }
                dirty = storageFailed = preserveOriginal = false;
            }
            catch (Exception e)
            {
                if (!storageFailed) { Warn(e); ++Revision; }
                storageFailed = true;
                dirty = true;
            }
        }

        public static void Flush() { if (dirty) Save(); }
        public static void StampSave(object save, object gameCase)
        {
            try
            {
                if (Data == null || !ReferenceEquals(activeCase, gameCase)) return;
                var type = save.GetType();
                type.GetField("dupery_history_id").SetValue(save, Data.id);
                var cursor = type.GetField("dupery_history_cursor");
                if (cursor != null) cursor.SetValue(save, Data.records.Count);
            }
            catch (Exception e) { Warn(e); }
        }

        private static string Previous(int address, string kind)
        {
            string value;
            return last.TryGetValue(address + "/" + kind, out value) ? value : null;
        }

        public static Record Add(int address, string kind, string text, bool unique = true)
        {
            if (Data == null || string.IsNullOrWhiteSpace(text)) return null;
            string previous = Previous(address, kind);
            if (unique && previous == text) return null;
            var r = new Record {
                sequence = Data.records.Count + 1, address = address, step = step, operationSource = actor,
                kind = kind, text = text, before = unique ? previous : null,
                time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            };
            Data.records.Add(r);
            last[address + "/" + kind] = text;
            dirty = true;
            ++Revision;
            return r;
        }
    }
}
