using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace DuperyHistoryMod
{
    public sealed class Entry
    {
        public string tag, body;
        public Record record;
    }
    public sealed class Section
    {
        public int step;
        public string title;
        public readonly List<Entry> rows = new List<Entry>();
    }

    public static partial class History
    {
        public static readonly string[] Filters = { "全部", "连锁", "手牌", "发言", "技能", "状态", "资源", "地点", "规则", "线索" };
        private static string FirstLine(string text) { return text.Split('\n')[0].Trim(); }
        private static string ListDiff(Record r)
        {
            if(string.IsNullOrEmpty(r.before)) return r.text;
            var old=new List<string>(r.before.Split('、')); old.Remove("空");
            var now=new List<string>(r.text.Split('、')); now.Remove("空");
            var plus=now.FindAll(n=>!old.Contains(n)); var minus=old.FindAll(n=>!now.Contains(n));
            return ((plus.Count==0?"":"新增 "+string.Join("、",plus.ToArray()))+
                (minus.Count==0?"":"  移除 "+string.Join("、",minus.ToArray()))).Trim();
        }
        private static bool PlaceEvent(Record r)
        {
            return r.kind.StartsWith("地点 ") || r.kind=="地点操作" || r.kind=="航行" || r.kind=="预计油耗" ||
                r.kind=="水雷" || r.kind=="洗牌机" || r.kind=="老虎机报价" || r.kind=="老虎机" || r.kind=="钟楼" || r.kind=="返航提示";
        }
        private static bool IsRule(Record r) {return r.kind=="案件线索" || (r.source??"").StartsWith("规则·");}
        private static readonly Regex Mentions = new Regex(@"#(\d+)");
        private static readonly Regex ExactNumber = new Regex(@"^#([0-9]+)$");
        private static string NewClue(Record r)
        {
            string prefix = r.before + "\n";
            return !string.IsNullOrEmpty(r.before) && r.text.StartsWith(prefix, StringComparison.Ordinal)
                ? r.text.Substring(prefix.Length) : r.text;
        }
        public static bool HasCards { get { return Data != null && (Previous(-1,"当前手牌") != null ||
            Data.records.Exists(r => r.kind == "换牌" || r.kind == "实际换牌" || r.kind == "赌狗实际弃牌")); } }
        private static bool About(Record r, int who)
        {
            if (who <= 0 || r.address == who || r.operationSource == who) return true;
            string related = r.related;
            if (IsOperation(r) || r.kind == "悬停高亮目标" || r.kind=="真相高亮" || r.kind=="原话高亮" || r.kind=="揭晓原话" || r.kind == "已显示关系连线" ||
                r.kind == "角色发言" || r.kind == "读档时可见发言" || r.kind == "真相")
                related += " " + r.text.Replace("地址 ", "#");
            if (r.kind == "道具线索") related += " " + NewClue(r);
            if (!string.IsNullOrEmpty(related))
                foreach (Match hit in Mentions.Matches(related))
                    if (hit.Groups[1].Value == who.ToString()) return true;
            return false;
        }

        private static string Category(Record r)
        {
            switch (r.kind)
            {
                case "换牌": case "实际换牌": case "赌狗实际弃牌": case "当前手牌": return "手牌";
                case "角色发言": case "读档时可见发言": case "揭晓原话": return "发言";
                case "选择提示": case "取消选择": case "技能结果": case "技能状态": case "技能操作": case "道具操作": case "地点操作": return "技能";
                case "预计油耗": case "油表": case "发现道具": case "舍弃道具": case "报纸": return "资源";
                case "操作结果": case "图标": case "出现": case "结算标记": return "状态";
                case "时间进度": case "亲自调查用时": case "声望": case "筹码": case "筹码变动": case "燃料": case "船位": case "生命": return "资源";
                case "可见身份": case "状态": case "位置": case "真相": case "结算已揭晓真相": case "结案": return "状态";
                default: return r.kind.StartsWith("背包 ") ? "资源" : "线索";
            }
        }

        private static string Heading(Record r)
        {
            if (r == null) return "开局";
            string verb = r.text.Replace("执行：", "").Replace("INVESTIGATE", "调查").Replace("ARREST", "逮捕").Replace("ABILITY", "发动技能").Replace("KILL", "击杀");
            if (r.kind == "技能操作" && verb.StartsWith("选择："))
                verb = "发动技能" + (verb.Length > 3 ? "  选了 " + verb.Substring(3).Replace("地址 ", "#") : "");
            return r.address > 0 ? Label(r.address, r.source) + " · " + verb : verb;
        }

        private static string Status(Record r)
        {
            string old = r.before ?? "", now = r.text;
            if (now == "角色隐藏") return "隐藏";
            if (now == "重新出现") return now;
            if (!now.Contains(" / ")) return now;
            var words = new List<string>();
            if (old == "角色隐藏") words.Add("重新出现");
            if (now.Contains("已逮捕") && !old.Contains("已逮捕")) words.Add("被逮捕");
            if (now.Contains("未逮捕") && old.Contains("已逮捕")) words.Add("解除逮捕");
            if (now.Contains("已死亡") && !old.Contains("已死亡")) words.Add("死亡");
            if (now.Contains("存活") && old.Contains("已死亡")) words.Add("复活");
            if (now.Contains("被遮蔽") && !old.Contains("被遮蔽")) words.Add("信息被遮蔽");
            if (now.Contains("信息可见") && old.Contains("被遮蔽")) words.Add("遮蔽解除");
            return string.Join("、", words.ToArray());
        }

        private static string Delta(Record r)
        {
            if (string.IsNullOrEmpty(r.before)) return r.text;
            string value = r.before + " → " + r.text;
            if (int.TryParse(r.before, out int a) && int.TryParse(r.text, out int b) && a != b)
                value += "  (" + (b > a ? "+" : "") + (b - a) + ")";
            return value;
        }

        private static int namedRevision = -1;
        private static readonly Dictionary<int,string> rowNames = new Dictionary<int,string>();
        // Keep secondary speakers searchable by the name on their card at
        // the time. Never look up their later alias or their final identity.
        private static void IndexNames()
        {
            if(namedRevision==Revision) return;
            var known=new Dictionary<int,string>();
            var masked=new HashSet<int>();
            rowNames.Clear();
            // A speech callback precedes the visual's identity update. Resolve
            // names at the end of that step, never from any later step.
            for(int i=0; i<Data.records.Count;)
            {
                int end=i;
                while(end<Data.records.Count && Data.records[end].step==Data.records[i].step)
                {
                    var r=Data.records[end++];
                    if(r.address<1) continue;
                    if(r.kind=="可见身份") known[r.address]=r.text;
                    if(r.kind=="状态")
                    {
                        if(r.text.Contains("遮蔽")||r.text=="角色隐藏") masked.Add(r.address);
                        else masked.Remove(r.address);
                    }
                }
                for(;i<end;++i)
                {
                    var r=Data.records[i];
                    if(!masked.Contains(r.address) && known.TryGetValue(r.address,out string current) &&
                        (r.kind=="角色发言" || r.kind=="技能状态" || r.kind=="状态" || r.kind=="取消选择" || r.kind=="悬停高亮目标"))
                        rowNames[r.sequence]=current;
                }
            }
            namedRevision=Revision;
        }
        private static Entry Format(Record r, int focus, string filter, Record op)
        {
            string t = r.text, tag = r.kind;
            // An effect on #2 under #1's heading must still say #2 when
            // viewing #2's own history, especially for speech and deaths.
            rowNames.TryGetValue(r.sequence,out var person);
            string who = r.address > 0 && (op != null ? r.address != op.address : r.address != focus) ? Label(r.address,person)+"  " : "";
            if(person==null && who!="") who=who.TrimEnd()+" ";
            switch (r.kind)
            {
                case "可见身份":
                    if (string.IsNullOrEmpty(r.before) && op != null && op.source == t && r.address == op.address && filter != "状态") return null;
                    tag = "身份"; t = Delta(r); break;
                case "角色发言": case "读档时可见发言": tag = "发言"; break;
                case "出现": t="出现在 "+t; tag="状态"; break;
                case "选择提示": case "取消选择": if(filter=="全部") return null; tag=r.kind=="选择提示"?"提示":"已取消"; break;
                case "查阅说明": case "可能转变": if(filter!="线索") return null; break;
                case "报纸": case "灯光": case "老虎机报价": if(filter=="全部") return null; break;
                case "操作结果": if(filter=="全部" && op!=null && r.address==op.address) return null; tag="结果"; break;
                case "揭晓原话": tag="原话"; break;
                case "结算标记": tag="标记"; break;
                case "预计油耗": tag="预估"; t=t+" 燃料"; break;
                case "换牌": tag = "换牌"; t = r.source + "\n" + t; break;
                case "实际换牌":
                    tag = "弃牌"; t = t.Replace("实际弃牌：", "").Replace("（按当时牌面记录；新手牌见全局手牌记录）", "").Trim(); break;
                case "赌狗实际弃牌": tag = "弃牌"; t = t.Replace("左手：", "左 ").Replace("右手：", "右 "); break;
                case "当前手牌": tag = string.IsNullOrEmpty(r.before) ? "手牌" : "牌面"; break;
                case "状态": t = Status(r); break;
                case "位置":
                    if (r.before == null && (filter != "状态" || focus < 1)) return null;
                    t = Delta(r); break;
                case "技能状态":
                    if (r.before == null && t == "无可用技能") return null;
                    tag = "技能"; t = t == "无可用技能" ? "已用完" : r.before == null ? "可用" : "恢复可用"; break;
                case "技能结果": tag = "结果"; t = t.Replace("已发动；", "").Replace("发动后：", ""); break;
                case "亲自调查用时": tag = "调查"; t = t.Replace("调查用时 ", "").Replace("亲自调查：耗时 ", ""); break;
                case "时间进度": tag = "时间"; t = Delta(r) + " 小时"; break;
                case "筹码": case "声望": case "船位": case "生命": case "燃料": case "洗牌机":
                    t = r.before==r.text ? r.text+"（收支抵消）" : Delta(r);
                    if(IsRule(r) && filter!="全部") t+="    "+r.source;
                    break;
                case "筹码变动": tag = "筹码"; break;
                case "公开嫌疑名单": tag = "嫌疑人"; t=ListDiff(r); break;
                case "公开阵营人数": tag = "人数"; break;
                case "悬停高亮目标": tag = "高亮"; t = t.Replace("地址 ", "#"); if(t=="无" && filter=="全部" && r.before==null) return null; break;
                case "已显示关系连线": tag = "连线"; break;
                case "结算已揭晓真相": tag = "真相"; break;
                case "当时身份说明": case "当时身份补充说明":
                    if (filter != "线索") return null;
                    tag = r.kind == "当时身份说明" ? "说明" : "补充"; break;
                case "案件线索": tag = "规则"; if(filter=="全部") t=FirstLine(t); break;
                case "身份线索": tag="线索"; break;
                case "道具线索": t = NewClue(r); break;
                default:
                    if (tag.StartsWith("地点 "))
                    {
                        if (r.before == null && filter != "线索" && filter!="地点") return null;
                        t = tag.Substring(3) + "  " + Delta(r); tag = "地点";
                    }
                    if (tag.StartsWith("背包 "))
                    {
                        if (r.before == null && t == "空") return null;
                        tag = tag.Substring(3); t = Delta(r);
                    }
                    break;
            }
            if (string.IsNullOrWhiteSpace(t)) return null;
            if (who!="" && tag.Contains("高亮")) who=who.TrimEnd()+" → ";
            return new Entry { tag = tag, body = (r.kind == "换牌" ? "" : who) + t, record = r };
        }

        // Group by real player actions. Newest actions come first, but keep
        // the ordering *inside* an action so chained draws read top to bottom.
        public static List<Section> Journal(int focus = -1, string filter = "全部", string search = "")
        {
            var result = new List<Section>();
            if (Data == null) return result;
            IndexNames();
            string query = RankSpace.Replace((search ?? "").Trim().Replace("＃","#")
                .Replace("♠","黑桃").Replace("♣","梅花").Replace("♦","方块").Replace("♥","红桃"),"$1$2");
            var numbered = ExactNumber.Match(query);
            int queryAddress = numbered.Success && int.TryParse(numbered.Groups[1].Value, out var parsed) ? parsed : -1;
            var records = Data.records;
            for (int end = records.Count; end > 0; )
            {
                int first = end - 1;
                int number = records[first].step;
                while (first > 0 && records[first - 1].step == number) --first;
                Record op = null;
                bool hasDraw = false, hasRead = false, hasTime=false,hasChain=false;
                Record failed=null;
                for (int i = first; i < end; ++i)
                {
                    var r = records[i];
                    if (IsOperation(r)) op = r;
                    if (r.kind == "换牌") hasDraw = true;
                    if (r.kind == "读档") hasRead = true;
                    if (r.kind == "时间进度") hasTime=true;
                    if (r.kind=="连锁")hasChain=true;
                    if (r.kind == "操作结果") failed=r;
                }
                bool related = op != null && About(op, focus);
                bool skill = op != null && (op.kind == "技能操作" || op.kind == "地点操作" || op.kind == "道具操作");
                bool place = op != null && PlaceEvent(op);
                var group = new Section { step = number, title = op != null ? Heading(op) : hasRead ? "读档现场" : "开局" };
                if(failed!=null && op!=null && op.address==failed.address && filter!="状态")
                    group.title=Label(op.address,op.source)+" · "+failed.text;
                for (int i = first; i < end; ++i)
                {
                    var r = records[i];
                    if (r == op || r.kind == "读档" || (r.kind == "当前手牌" && hasDraw)) continue;
                    if(r.kind=="连锁" || r.kind=="追溯")
                    {
                        if(filter=="全部" && r.effectKind=="换牌")continue;
                        if(filter=="连锁" || (filter=="全部" && (query.Length>0 || r.kind=="追溯") && About(r,focus)) ||
                            (filter=="规则" && r.text.Contains("规则·") && About(r,focus)))
                            group.rows.Add(new Entry{tag=r.source,body=r.text,record=r});
                        continue;
                    }
                    if(filter=="规则" && hasChain && r.kind=="换牌")continue;
                    if (!About(r, focus) && !(related && skill && r.operationSource == op.address)) continue;
                    string category = Category(r);
                    if (filter != "全部" && category != filter && !(filter == "技能" && skill) &&
                        !(filter=="规则" && IsRule(r)) && !(filter=="地点" && (PlaceEvent(r) || (place && (category=="资源" || category=="手牌" || category=="状态")))) &&
                        !(filter=="线索" && (r.kind=="报纸" || r.kind=="图标" || r.kind=="油表"))) continue;
                    if (filter == "全部" && r.kind == "技能状态" && r.text == "无可用技能" && skill && op.address == r.address) continue;
                    if (hasTime && r.kind=="亲自调查用时" && query.Length==0) continue;
                    bool searched = filter=="全部" && query.Length>0 && (r.text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 || r.kind.Contains(query) || (r.source??"").Contains(query));
                    var row = Format(r,focus,searched?"线索":filter,op);
                    if(row!=null && r.kind=="结算标记" && query.Length==0)
                    {
                        var truth=group.rows.Find(e=>e.record.kind=="真相" && e.record.address==r.address);
                        if(truth!=null){truth.body+="  ·  "+r.text;continue;}
                    }
                    if (row != null) group.rows.Add(row);
                }
                bool matched = queryAddress > 0 ? (op != null && About(op, queryAddress)) || group.rows.Exists(e => About(e.record,queryAddress)) :
                    query.Length == 0 || group.title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    group.rows.Exists(e => (e.tag + " " + e.body).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                if(filter=="连锁")
                {
                    if(matched && group.rows.Count!=0 && group.rows.Exists(e=>About(e.record,focus)))result.Add(group);
                    end=first;
                    continue;
                }
                if(query.Length>0 && group.title.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0 && queryAddress<1)
                    group.rows.RemoveAll(e=>(e.tag+" "+e.body).IndexOf(query,StringComparison.OrdinalIgnoreCase)<0);
                if(queryAddress>0 && (op==null || !About(op,queryAddress)))
                    group.rows.RemoveAll(e=>!About(e.record,queryAddress));
                if (matched && (group.rows.Count != 0 || (related && (filter == "全部" || (skill && filter == "技能") || (place && filter=="地点")))))
                    result.Add(group);
                end = first;
            }
            return result;
        }

        // Reconstruct exclusively from the immutable presentation log. This
        // deliberately never consults the live board or a later identity.
        public static Section AtStep(int number)
        {
            if (Data == null || number < 0 || number > step) return null;
            var state = new Dictionary<string, Record>();
            var seen = new SortedSet<int>();
            var locations = new SortedDictionary<string,string>();
            var rules = new List<string>();
            var draws = new List<Record>();
            var effects = new List<Record>();
            Record op = null;
            foreach (var r in Data.records)
            {
                if (r.step > number) break;
                if (r.step == number && IsOperation(r)) op = r;
                if (r.step == number && r.kind == "换牌") draws.Add(r);
                if (r.step == number && (r.kind == "连锁" || r.kind=="追溯")) effects.Add(r);
                if (r.address > 0) seen.Add(r.address);
                if (r.kind.StartsWith("地点 ")) locations[r.kind.Substring(3)] = r.text;
                if (r.kind == "案件线索") rules.Add(FirstLine(r.text));
                string kind = r.kind == "读档时可见发言" ? "角色发言" : r.kind;
                state[r.address + "/" + kind] = r;
            }
            string Find(int address, string kind)
            { return state.TryGetValue(address + "/" + kind, out var row) ? row.text : ""; }
            var point = new Section { step = number, title = op != null ? Heading(op) : Find(-1,"读档") != "" ? "读档现场" : "开局" };
            void Row(string tag, string text)
            {
                if (text.Length > 0) point.rows.Add(new Entry { tag = tag, body = text, record = new Record { kind = "回看" } });
            }
            foreach(var e in effects)point.rows.Add(new Entry{tag=e.source,body=e.text,record=e});
            if(effects.Count==0)foreach (var draw in draws)
                point.rows.Add(new Entry {tag="换牌",body=draw.source + "\n" + draw.text,record=draw});
            Row(draws.Count > 0 ? "换后" : "手牌", Find(-1,"当前手牌"));
            foreach (var r in Data.records)
                if(r.step==number && (r.kind=="预计油耗" || r.kind=="操作结果" || r.kind=="返航提示" || (r.kind=="出现" && !effects.Exists(e=>e.effectKind=="打捞" && About(e,r.address))) || r.kind=="灯光" || r.kind=="选择提示"))
                    Row(r.kind,(r.address>0?"#"+r.address+" ":"")+r.text);
            var stats = new List<string>();
            foreach (string k in new[]{"筹码","声望","时间进度","船位","燃料","油表","生命","洗牌机"})
            {
                string value = Find(-1,k);
                if (value.Length > 0) stats.Add(k == "时间进度" ? value + " 小时" : k + " " + value);
            }
            Row("资源",string.Join("    ",stats.ToArray()));
            var items = new List<string>();
            for (int i=1;i<=4;++i)
            {
                string item = Find(-1, "背包 " + i + " 号格");
                if (item != "" && item != "空") items.Add(i+" 号格 "+item);
            }
            Row("背包",string.Join("    ",items.ToArray()));
            Row("人数",Find(-1,"公开阵营人数"));
            var doors = new List<string>();
            foreach (int address in seen)
            {
                string status = Find(address,"状态"), title = Find(address,"可见身份"), truth = Find(address,"真相");
                string id = "#" + address;
                if (truth.Length > 0)
                {
                    string marks=Find(address,"结算标记"), before=Find(address,"揭晓原话");
                    Row(id,truth+(marks==""?"":"  ·  "+marks));
                    if(before!="") Row("原话",id+" "+before);
                    if(Find(address,"图标")!="") Row("图标",id+" "+Find(address,"图标"));
                    continue;
                }
                if (status == "角色隐藏") { Row(id, "已隐藏"); continue; }
                if (string.IsNullOrEmpty(title) && (status == "" || status == "重新出现")) { doors.Add(id); continue; }
                bool obscured = status.Contains("被遮蔽");
                var detail = new List<string>();
                if (!obscured && title.Length > 0) detail.Add(title);
                if (obscured) detail.Add("信息被遮蔽");
                if (status.Contains("已逮捕")) detail.Add("已逮捕");
                if (status.Contains("已死亡")) detail.Add("死亡");
                if (Find(address,"技能状态") == "技能可用" && !status.Contains("已死亡") && !status.Contains("已逮捕") && !obscured) detail.Add("技能可用");
                string speech = Find(address,"角色发言");
                string body = string.Join(" · ",detail.ToArray());
                if (speech.Length > 0 && !obscured && speech!="发言已清空") body += "    " + speech;
                Row(id,body);
            }
            Row("未调查",string.Join("  ",doors.ToArray()));
            Row("嫌疑人",Find(-1,"公开嫌疑名单"));
            Row("可能转变",Find(-1,"可能转变"));
            var places = new List<string>();
            foreach (var place in locations) places.Add(place.Value + " " + place.Key);
            Row("地点",string.Join("    ",places.ToArray()));
            foreach (string kind in new[]{"道具线索","报纸","老虎机","水雷","钟楼","法槌","结案","结案线索"}) Row(kind,Find(-1,kind));
            if(Find(-1,"老虎机")=="") Row("老虎机",Find(-1,"老虎机报价"));
            foreach(var r in Data.records) if(r.step<=number && r.kind=="身份线索") Row("线索",r.text);
            Row("规则",string.Join("、",rules.ToArray()));
            return point;
        }
        public static int LastStep { get { return step; } }

        private static List<string> PageLines(object visual)
        {
            int focus = Convert.ToInt32(Get(visual, "address"));
            var list = new List<string>();
            foreach (var group in Journal(focus))
            {
                // A small character card has room for about two short lines.
                // Keep each draw and its issuer together on one page per side.
                for (int i = group.rows.Count - 1; i >= 0; --i)
                {
                    var row = group.rows[i]; var r = row.record;
                    if (r.kind == "换牌")
                    {
                        foreach (string line in r.text.Split('\n')) list.Add(r.source + "\n" + line);
                    }
                    else if (r.address == focus || r.operationSource == focus || About(r,focus))
                    {
                        if (row.tag == "发言") list.Add(r.address==focus ? row.body : "#"+r.address+"  "+r.text);
                        else if (row.tag != "说明" && row.tag != "补充") list.Add(row.tag + "  " + row.body);
                    }
                }
                if (group.step > 0) list.Add(group.title);
            }
            return list;
        }

        public static string FullHistory(object visual)
        {
            if (!HasHistory(visual)) return "";
            var b = new StringBuilder();
            foreach (var group in Journal(Convert.ToInt32(Get(visual, "address"))))
            {
                if (b.Length > 0) b.Append("\n\n");
                b.Append(group.title);
                foreach (var row in group.rows) b.Append("\n").Append(row.tag).Append("  ").Append(row.body);
            }
            SetCounter(visual, false);
            return b.Length == 0 ? "暂无记录" : b.ToString();
        }
    }
}
