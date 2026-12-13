using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DuperyHistoryMod
{
    public static partial class History
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Dictionary<Type, Dictionary<string, MemberInfo>> Members = new Dictionary<Type, Dictionary<string, MemberInfo>>();

        // All game types stay on the game side of the assembly boundary. Cache
        // missing fields as well, since the payload varies across regions.
        public static object Get(object o, string name)
        {
            if (o == null) return null;
            Type type = o as Type ?? o.GetType();
            Dictionary<string, MemberInfo> map;
            if (!Members.TryGetValue(type, out map)) Members[type] = map = new Dictionary<string, MemberInfo>();
            MemberInfo member;
            if (!map.TryGetValue(name, out member))
            {
                for (var t = type; t != null && member == null; t = t.BaseType)
                    member = (MemberInfo)t.GetField(name, Flags | BindingFlags.DeclaredOnly) ?? t.GetProperty(name, Flags | BindingFlags.DeclaredOnly);
                map[name] = member;
            }
            var target = o is Type ? null : o;
            if (member is FieldInfo field) return field.GetValue(target);
            return (member as PropertyInfo)?.GetValue(target, null);
        }

        public static object Call(object o, string name)
        { return o == null ? null : o.GetType().GetMethod(name, Flags, null, Type.EmptyTypes, null)?.Invoke(o, null); }
        private static bool Flag(object o, string n) { return Equals(Get(o, n), true); }
        private static Type GameType(string name) { return Type.GetType(name + ", Assembly-CSharp", true); }
        private static void Warn(Exception e) { Error = e.GetBaseException().Message; Debug.LogWarning("[DuperyHistory] " + e); }
        private static string TextOf(object obj) { return Plain(Convert.ToString(Get(obj, "text"))); }
        private static int AddressOf(object role)
        {
            object n = Call(role, "getAddress");
            return n == null ? -1 : Convert.ToInt32(n);
        }
        private static readonly Regex Sprites = new Regex("<sprite[^>]*?name=[\"']?([^\"' >]+)[^>]*>", RegexOptions.IgnoreCase);
        private static readonly Regex Tags = new Regex("<[^>]*>");
        private static readonly Regex RankSpace = new Regex(@"(红桃|方块|梅花|黑桃)[ \u00a0]+(10|[2-9AJQK])(?![0-9])");
        private static string Plain(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            string t = Sprites.Replace(value, m => Sprite(m.Groups[1].Value));
            // Chinese localisation often includes a word AND its inline icon.
            // Collapse only those duplicates created by an icon.
            t = Tags.Replace(t.Replace("<br>", "\n"), "").Replace("\r", "").Replace("\u200B","").Trim();
            if (value.IndexOf("<sprite", StringComparison.OrdinalIgnoreCase) >= 0)
                t = t.Replace("筹码筹码", "筹码").Replace("相邻相邻", "相邻").Replace("周围周围", "周围");
            return RankSpace.Replace(t,"$1$2");
        }
        private static string Sprite(string name)
        {
            switch (name)
            {
                case "s_heart": return "红桃"; case "s_diamond": return "方块";
                case "s_club": return "梅花"; case "s_spade": return "黑桃";
                case "c_jack": return "J"; case "c_queen": return "Q"; case "c_king": return "K";
                case "chip": return "筹码"; case "adjacent": return "相邻";
                case "surrounding": return "周围"; case "Keypoint": return "·";
                case "Ability_On": return "技能可用"; case "Ability_Off": return "技能已用";
                default: return "[" + name + "]";
            }
        }

        private static int hoverSource = -1, lineSource = -1;
        private static readonly List<string> hoverTargets = new List<string>(), lineTargets = new List<string>();
        private static readonly Dictionary<string, string> positionNames = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> locationNames = new Dictionary<string, string>();
        private static readonly SortedSet<int> addresses = new SortedSet<int>();
        private sealed class LineInfo { public string from, to, colour; }
        private static readonly ConditionalWeakTable<object, LineInfo> lineInfo = new ConditionalWeakTable<object, LineInfo>();
        private static void ResetObservations()
        {
            hoverSource = lineSource = -1;
            hoverTargets.Clear(); lineTargets.Clear(); positionNames.Clear(); locationNames.Clear(); addresses.Clear();
            pages = new ConditionalWeakTable<object, PageState>();
            truthStarted = false;
            deferred.Clear(); bells.Clear();
            ResetSignals();
        }
        public static int[] Addresses()
        {
            int[] values = new int[addresses.Count];
            addresses.CopyTo(values);
            return values;
        }
        private static string DisplayName(int address)
        {
            string status = Previous(address, "状态") ?? "";
            return status.Contains("遮蔽") || status.Contains("隐藏") ? "" : Previous(address, "可见身份") ?? "";
        }
        private static string Label(int address, string name)
        {
            if (address <= 0) return name ?? "";
            return "#" + address + (string.IsNullOrWhiteSpace(name) ? "" : " " + name);
        }

        public static void Ready()
        {
            settingUp = loading = false;
            actor = -1;
            Flush();
        }
        public static void Attach(object host)
        {
            try { HoverDriver.Attach(host); }
            catch (Exception e) { Warn(e); }
        }
        public static bool ReadyToView { get { return Data != null && !settingUp; } }
        public static bool JournalOpen() { return HoverDriver.Opened; }
        public static string Person(int address)
        {
            string truth = Previous(address, "真相");
            return Label(address, string.IsNullOrEmpty(truth) ? DisplayName(address) : truth.Split('·')[0].Trim());
        }

        // Take the text that CharacterVisual actually wrote. Never call info or
        // truth generators again: some roles roll a random statement on demand.
        public static void Capture(object visual)
        {
            try
            {
                if (Data == null || Flag(visual, "truth_time") || Flag(visual, "hidden") || !Flag(visual, "investigated") || Flag(visual, "dead")) return;
                if (Equals(Call(Get(visual, "role_data"), "getIsDead"), true)) return;
                int address = Convert.ToInt32(Get(visual, "address"));
                string speech = Plain(Get(visual, "current_dialogue") as string);
                if(speech.Length==0 && Previous(address,"角色发言")!=null) speech="发言已清空";
                if (loading && (speech == Previous(address, "读档时可见发言") || speech == Previous(address, "角色发言"))) return;
                Add(address, "角色发言", speech);
            }
            catch (Exception e) { Warn(e); }
        }

        public static void Snapshot(object visual, object snapshot = null)
        {
            try
            {
                if (Data == null || Flag(visual, "truth_time")) return;
                int address = Convert.ToInt32(Get(visual, "address"));
                if (Flag(visual, "hidden"))
                {
                    if (addresses.Contains(address) || Previous(address, "位置") != null) Add(address, "状态", "角色隐藏");
                    return;
                }
                bool first=addresses.Add(address) && Previous(address,"位置")==null;
                object role = Get(visual, "role_data");
                string position = Convert.ToString(Call(role, "getBoardPosition"));
                if(first && !settingUp && step>0) Add(address,"出现",position,false);
                if (!string.IsNullOrEmpty(position))
                {
                    string old=Previous(address,"位置");
                    if(old!=null && old!=position && At(old)=="#"+address) positionNames.Remove(old);
                    positionNames[position] = "#" + address;
                    Add(address, "位置", position);
                }
                bool seen = Flag(visual, "investigated"), dead = Flag(visual, "dead"), arrested = Flag(visual, "arrested");
                bool obscured = Flag(visual, "obscured");
                if(action!=null && actor==address && !dead)
                {
                    if(action.text=="调查" && !seen && !arrested) Add(address,"操作结果","调查受阻",false);
                    if(action.text=="逮捕" && !arrested) Add(address,"操作结果","未能逮捕",false);
                }
                if (!seen && !dead && !arrested)
                {
                    if (Previous(address, "状态") == "角色隐藏") Add(address, "状态", "重新出现");
                    return;
                }
                // A pointer may have entered a closed door before the knock.
                // Once opened, it should work without moving the mouse away.
                if (!settingUp && Flag(visual,"is_hovering") && CanInspect(visual)) HoverDriver.Enter(visual);
                string name = Plain(CleanTitle(Convert.ToString(Get(Get(visual, "character_name"), "text"))));
                if (seen && (!obscured || arrested) && name.Trim('?', '？').Length > 0) Add(address, "可见身份", name);
                Add(address, "状态", (dead ? "已死亡" : "存活") + " / " + (arrested ? "已逮捕" : "未逮捕") + " / " + (obscured ? "信息被遮蔽" : "信息可见"));
                if (dead || !seen || obscured) return;
                if(arrested) ReadIcon(visual,address);
                object visible = Get(visual, "visual_data");
                if (!string.IsNullOrEmpty(name) && Plain(Convert.ToString(Get(visible, "name"))) == name)
                {
                    Add(address, "当时身份说明", Description(visible,snapshot));
                    if (Get(visible, "extra_descriptions") is IEnumerable extras)
                    {
                        var descriptions = new List<string>();
                        foreach (object item in extras) descriptions.Add(Plain(Convert.ToString(Get(item, "Item2"))));
                        Add(address, "当时身份补充说明", string.Join("\n", descriptions.ToArray()));
                    }
                }
                Add(address, "技能状态", Flag(visual, "ability_available") ? "技能可用" : "无可用技能");
            }
            catch (Exception e) { Warn(e); }
        }

        private static bool truthStarted;
        public static void BeginTruth()
        {
            if (Data == null || truthStarted) return;
            try
            {
                truthStarted = true;
                if (action != null) EndAction();
                ++step;
                Add(-1, "揭晓", "揭晓真相", false);
            }
            catch (Exception e) { Warn(e); }
        }
        public static void Truth(string written, object visual)
        {
            try
            {
                if (Data == null || !Flag(visual, "truth_time")) return;
                BeginTruth();
                int address = Convert.ToInt32(Get(visual, "address"));
                addresses.Add(address);
                string title = Plain(CleanTitle(Convert.ToString(Get(Get(visual, "character_name"), "text"))));
                string text = Plain(written);
                Add(address, "真相", title + (text.Length == 0 ? "" : " · " + text));
                RevealSources(address,title);
            }
            catch (Exception e) { Warn(e); }
        }

        public static void Outcome(object manager, bool solved)
        {
            try
            {
                string comment = TextOf(Get(manager, "case_end_text"));
                Add(-1, "结案", (solved ? "破案成功" : "破案失败") + (comment.Length == 0 ? "" : "  " + comment));
            }
            catch (Exception e) { Warn(e); }
        }

        // Only publish actual focus calls and drawn lines. Construction alone
        // doesn't mean that the player saw a hidden connection.
        public static void BeginHover(int address) { hoverSource = address; hoverTargets.Clear(); hoverKind="悬停高亮目标"; }
        public static void FocusCharacter(object visual, bool focused)
        {
            try
            {
                if (!focused || Flag(visual,"hidden")) return;
                if (picking) choices.Add("#"+Get(visual,"address"));
                else if(hoverSource>0) hoverTargets.Add("#" + Get(visual, "address"));
            }
            catch (Exception e) { Warn(e); }
        }
        public static void FocusLocation(object visual, bool focused)
        {
            try
            {
                if (hoverSource > 0 && focused)
                {
                    string pos=Convert.ToString(Call(Get(visual,"location_data"),"getBoardPosition"));
                    hoverTargets.Add(PlaceLabel(pos,LocalLocation(TextOf(Get(visual,"name_text")))));
                }
            }
            catch (Exception e) { Warn(e); }
        }
        public static void EndHover()
        {
            try
            {
                if (hoverSource <= 0) return;
                hoverTargets.Sort(StringComparer.Ordinal);
                Add(hoverSource, hoverKind, hoverTargets.Count == 0 ? "无" : string.Join("、", hoverTargets.ToArray()));
            }
            catch (Exception e) { Warn(e); }
            finally { hoverSource = -1; hoverTargets.Clear(); }
        }
        public static void RegisterLine(object settings, object from, object to, object colour)
        {
            try
            {
                LineInfo line = lineInfo.GetOrCreateValue(settings);
                line.from = Convert.ToString(from); line.to = Convert.ToString(to);
                switch (Convert.ToString(colour))
                {
                    case "WHITE": line.colour = "白"; break; case "BLACK": line.colour = "黑"; break;
                    case "BLUE": line.colour = "蓝"; break; case "YELLOW": line.colour = "黄"; break;
                    case "RED": line.colour = "红"; break; case "PURPLE": line.colour = "紫"; break;
                    default: line.colour = ""; break;
                }
            }
            catch (Exception e) { Warn(e); }
        }
        public static void BeginLines(object role)
        {
            try { lineSource = AddressOf(role); lineTargets.Clear(); }
            catch (Exception e) { lineSource = -1; Warn(e); }
        }
        private static string At(string pos)
        { return positionNames.TryGetValue(pos, out string name) ? PlaceLabel(pos,name) : pos; }
        public static void DrawLine(object settings)
        {
            try
            {
                if (lineSource > 0 && lineInfo.TryGetValue(settings, out var line))
                    lineTargets.Add(line.colour + "线 " + At(line.from) + " → " + At(line.to));
            }
            catch (Exception e) { Warn(e); }
        }
        public static void EndLines()
        {
            try
            {
                if (lineSource > 0 && lineTargets.Count > 0) Add(lineSource, "已显示关系连线", string.Join("\n", lineTargets.ToArray()));
            }
            catch (Exception e) { Warn(e); }
            finally { lineSource = -1; lineTargets.Clear(); }
        }
    }
}
