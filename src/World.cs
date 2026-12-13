using System;
using System.Collections;
using System.Collections.Generic;

namespace DuperyHistoryMod
{
    public static partial class History
    {
        private static string ClassName(string value)
        {
            switch (value)
            {
                case "INNOCENT": return "老实人"; case "MEDDLER": return "搅局者";
                case "UNDERLING": return "爪牙"; case "TRAITOR": return "叛徒";
                default: return value;
            }
        }

        public static void ObserveCase(object snapshot)
        {
            if (Data == null) return;
            try
            {
                object payload = Get(snapshot, "payload");
                if (payload == null) return;
                if (Get(payload, "left_card") != null || Get(payload, "right_card") != null)
                {
                    string left = Card(Get(payload, "left_card")), right = Card(Get(payload, "right_card"));
                    Add(-1, "当前手牌", "左 " + left + "    右 " + right);
                    Add(-1, "筹码", Flag(payload, "chips_hidden") ? "隐藏" : Convert.ToString(Get(payload, "chips")));
                }
                if (Get(payload, "reputation") != null)
                {
                    Add(-1, "声望", Flag(snapshot, "reputation_hidden") ? "隐藏" : Convert.ToString(Get(payload, "reputation")));
                }
                object clock = Get(snapshot, "visual_hours_passed");
                if (clock != null) Add(-1, "时间进度", Convert.ToString(clock));
                object boat = Get(payload, "boat");
                if (boat != null)
                {
                    Add(-1, "船位", Convert.ToString(Get(boat, "position")));
                    Add(-1, "燃料", Flag(boat, "fuel_hidden") ? "隐藏" : Convert.ToString(Get(boat, "visual_fuel")));
                }
                ObservePouch(snapshot);
            }
            catch (Exception e) { Warn(e); }
            try
            {
                if (Get(snapshot, "classification_ratio") is IEnumerable ratio)
                {
                    var counts = new List<string>();
                    foreach (object pair in ratio)
                        counts.Add(ClassName(Convert.ToString(Get(pair, "Key"))) + " " + Get(pair, "Value"));
                    Add(-1, "公开阵营人数", string.Join("   ", counts.ToArray()));
                }
                if (Get(snapshot, "locations") is IDictionary places)
                {
                    locationNames.Clear();
                    foreach (object location in places.Values)
                    {
                        string pos = Convert.ToString(Call(location, "getBoardPosition"));
                        string name = LocationName(location);
                        locationNames[pos] = name;
                        positionNames[pos] = name;
                        Add(-1, "地点 " + pos, name);
                    }
                }
            }
            catch (Exception e) { Warn(e); }
        }

        public static void ObservePouch(object snapshot)
        {
            try
            {
                object payload = Get(snapshot, "payload");
                if (Data == null || Get(payload, "current_health") == null) return;
                Add(-1, "生命", Get(payload, "current_health") + "/" + Get(payload, "max_health"));
                object pouch = Get(payload, "pouch");
                if (Get(pouch, "all_slots") is IEnumerable slots)
                {
                    foreach (object slot in slots)
                    {
                        var item = Get(slot, "item");
                        string value = "空";
                        if (Flag(item, "is_some"))
                        {
                            object entry = Get(item, "value");
                            value = Plain(Convert.ToString(Get(entry, "name")));
                            object remaining = Get(entry, "uses_remaining");
                            if (remaining != null && Convert.ToInt32(remaining) >= 0)
                                value += " ×" + remaining;
                        }
                        Add(-1, "背包 " + Slot(Get(slot, "position")), value);
                    }
                }
                if (Get(pouch, "item_info") is IEnumerable info)
                {
                    var notes = new List<string>();
                    foreach (object line in info) notes.Add(Plain(Convert.ToString(line)));
                    Add(-1, "道具线索", string.Join("\n", notes.ToArray()));
                }
            }
            catch (Exception e) { Warn(e); }
        }

        public static void ObserveClue(object visual)
        { ObserveRule(visual,true); }
        public static void ObserveRule(object visual,bool rule)
        {
            try
            {
                if (Data == null) return;
                string text = Plain(Convert.ToString(Get(visual, "explain_string")));
                if (!Data.records.Exists(r => (r.kind == "案件线索" || r.kind=="身份线索") && r.text == text))
                    Add(-1, rule ? "案件线索" : "身份线索", text, false);
            }
            catch (Exception e) { Warn(e); }
        }

        // End-of-case UI reveals. Only record what has just been displayed,
        // after the game's reveal call. Never use the private suspect set.
        public static void SuspectsShown(object manager)
        {
            try
            {
                if (Data == null || !(Get(manager,"suspects") is IEnumerable visible)) return;
                var names = new List<string>();
                var possible = new List<string>();
                string parent = "";
                foreach (object suspect in visible)
                {
                    string name = TextOf(Get(suspect,"character_name"));
                    if(name.Length==0) continue;
                    if (Flag(suspect,"indented"))
                    {
                        if(parent.Length>0) possible.Add(parent+" → "+name);
                        continue;
                    }
                    parent=name;
                    names.Add(name);
                }
                names.Sort(StringComparer.Ordinal);
                Add(-1,"公开嫌疑名单",names.Count==0 ? "空" : string.Join("、",names.ToArray()));
                if(possible.Count>0) Add(-1,"可能转变",string.Join("、",possible.ToArray()));
            }
            catch (Exception e) { Warn(e); }
        }
        public static void RevealedLocation(object location, bool useCover)
        {
            try
            {
                if (Data == null || useCover || !truthStarted) return;
                string pos = Convert.ToString(Call(location,"getBoardPosition"));
                string name = LocationName(location,true);
                if (string.IsNullOrEmpty(pos) || string.IsNullOrEmpty(name)) return;
                locationNames[pos] = positionNames[pos] = name;
                Add(-1,"地点 " + pos,name);
            }
            catch (Exception e) { Warn(e); }
        }
        public static void RevealedChips(object manager)
        {
            try
            {
                if (Data != null && truthStarted && !Flag(manager,"previous_hidden"))
                    Add(-1,"筹码",Convert.ToString(Get(manager,"previous_chips")));
            }
            catch (Exception e) { Warn(e); }
        }

        public static void LocationUpdate(object visual)
        {
            try
            {
                if (Data == null) return;
                if (Get(visual, "is_shuffler_open") != null)
                    Add(-1, "洗牌机", !Flag(visual,"is_shuffler_open") ? "已关闭" : Get(visual, "last_cost") + " 筹码");
                if (Flag(visual, "info_state")) Add(-1, "老虎机", TextOf(Get(visual, "info_text")));
                else if(Get(visual,"ability_cost_text")!=null) Add(-1,"老虎机报价",TextOf(Get(visual,"ability_cost_text")));
                if (Flag(visual, "exploded")) Add(-1, "水雷", "已引爆");
            }
            catch (Exception e) { Warn(e); }
        }

        public static void Ring(bool start)
        {
            try { if (start && !settingUp) Add(-1, "钟楼", "响钟", false); }
            catch (Exception e) { Warn(e); }
        }
        public static void ClockSignal(object tower,bool start)
        {
            try
            {
                if(start) Ring(true);
                else if(!settingUp && Flag(Get(tower,"ring_runner"),"is_running")) Add(-1,"钟楼","停钟");
            }
            catch(Exception e){ Warn(e); }
        }

        public static void Gavel(bool shown)
        {
            try { Add(-1, "法槌", shown ? "出现" : "消失"); }
            catch (Exception e) { Warn(e); }
        }

        public static void ChipChange(object manager, int delta)
        {
            try
            {
                if (!settingUp && delta != 0 && Flag(manager, "previous_hidden") && Get(manager, "last_text") != null)
                    Add(-1, "筹码变动", (delta > 0 ? "+" : "") + delta, false);
            }
            catch (Exception e) { Warn(e); }
        }
    }
}
