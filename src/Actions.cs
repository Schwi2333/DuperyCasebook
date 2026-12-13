using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace DuperyHistoryMod
{
    public static partial class History
    {
        private static Record action;
        private static object investigationHandler;
        private static int investigationAddress, investigationHour;
        private static string nextSource;
        private static int nextRole, nextRelated;

        private static void ResetAction()
        {
            actor = -1;
            action = null;
            investigationHandler = null;
            ClearDraw();
            ResetEffects();
        }

        public static bool IsOperation(Record r)
        {
            return r.kind == "操作" || r.kind == "技能操作" || r.kind == "地点操作" ||
                r.kind == "道具操作" || r.kind == "航行" || r.kind == "揭晓";
        }

        private static void StartAction(int address, string kind, string text)
        {
            if (Data == null || loading) return;
            if (action != null) EndAction();
            ++step;
            actor = address;
            action = Add(address, kind, text, false);
            StartEffects();
            if (action != null && actor > 0) action.source = DisplayName(actor);
            CommitChoices(address,kind);
            if(kind!="航行") navigationPos=null;
        }

        public static void Action(object interaction, int address)
        {
            try
            {
                switch (Convert.ToString(interaction))
                {
                    case "INVESTIGATE": StartAction(address, "操作", "调查"); break;
                    case "ARREST": StartAction(address, "操作", "逮捕"); break;
                    case "ABILITY": StartAction(address, "技能操作", "发动技能"); break;
                    case "KILL": StartAction(address, "操作", "击杀"); break;
                    default: StartAction(address, "操作", "互动"); break;
                }
            }
            catch (Exception e) { Warn(e); }
        }

        public static void BeforeInvestigation(object handler, object interaction, int address)
        {
            investigationHandler = null;
            try
            {
                if (Convert.ToString(interaction) != "INVESTIGATE" || loading || Data == null) return;
                object snapshot = Get(handler, "last_snap");
                object hour = Get(snapshot,"visual_hours_passed");
                var roles = Get(snapshot, "address_occupents") as IDictionary;
                if(roles!=null && roles.Contains(address))CheckBlock(roles[address],address);
                if (hour == null || roles == null || !roles.Contains(address) || Equals(Call(roles[address], "getIsInvestigated"), true)) return;
                investigationHour = Convert.ToInt32(hour);
                investigationAddress = address;
                investigationHandler = handler;
            }
            catch (Exception e) { Warn(e); }
        }

        public static void AfterInvestigation(object handler)
        {
            if (!ReferenceEquals(handler, investigationHandler) || handler == null) return;
            investigationHandler = null;
            try
            {
                object snapshot = Get(handler, "last_snap");
                var roles = Get(snapshot, "address_occupents") as IDictionary;
                if (roles == null || !roles.Contains(investigationAddress)) return;
                object role = roles[investigationAddress];
                if (!Equals(Call(role, "getIsInvestigated"), true) || Equals(Call(role, "getIsHidden"), true) || Equals(Call(role, "getIsObscured"), true)) return;
                if (Convert.ToString(Get(Call(role, "getVisualRole"), "role")) != "CHATTER_BOX") return;
                object hour = Get(snapshot,"visual_hours_passed");
                if (hour != null) Add(investigationAddress, "亲自调查用时", "表盘变化 " + (Convert.ToInt32(hour) - investigationHour) + " 小时", false);
            }
            catch (Exception e) { Warn(e); }
        }

        private static string Target(object target)
        {
            if (target is int) return "#" + target;
            object address = Get(target, "address");
            if (address != null) return "#" + address;
            object card = Get(target, "card_picked");
            if (card != null)
            {
                string side = ReferenceEquals(card, Get(activeCase, "left_card")) ? "左 " : ReferenceEquals(card, Get(activeCase, "right_card")) ? "右 " : "";
                return side + Card(card);
            }
            object position = Get(target, "position");
            if (position != null)
            {
                string key = Convert.ToString(position);
                return locationNames.TryGetValue(key, out var place) ? PlaceLabel(key,place) : "格位 " + key;
            }
            object role = Get(target, "role");
            if (role != null)
            {
                var translate = role.GetType().Assembly.GetType("TextHelper")?.GetMethod("toStringPlain", Flags, null, new[] { role.GetType() }, null);
                if (translate != null) return Plain(Convert.ToString(translate.Invoke(null, new[] { role })));
                return "嫌疑人";
            }
            return "目标";
        }

        private static string Selections(object targets)
        {
            var parts = new List<string>();
            if (targets is IEnumerable list) foreach (object t in list) parts.Add(Target(t));
            return parts.Count == 0 ? "" : "  选了 " + string.Join("、", parts.ToArray());
        }

        public static void Ability(int address, object targets)
        {
            // The game mutates targets in place. Freeze only the player's choice
            // here, keeping it distinct from the eventual visible outcome.
            try { StartAction(address, "技能操作", "发动技能" + Selections(targets)); }
            catch (Exception e) { Warn(e); StartAction(address, "技能操作", "发动技能"); }
        }

        private static string LocalLocation(string name)
        {
            switch ((name ?? "").Trim().ToUpperInvariant())
            {
                case "CARD SHUFFLER": case "CARD_SHUFFLER": return "洗牌机";
                case "CRIME SCENE": return "犯罪现场";
                case "SLOT MACHINE": return "老虎机";
                case "CLOCK TOWER": return "钟楼";
                case "DOCKS": return "码头";
                case "NAVAL MINE": return "水雷";
                default: return name;
            }
        }

        private static string LocationName(object location, bool revealed = false)
        {
            var shown = revealed ? location : (Get(location, "visual_location") ?? location);
            if (Convert.ToString(Get(shown, "location_type")) == "CARD_SHUFFLER") return "洗牌机";
            return LocalLocation(Plain(Convert.ToString(Get(shown, "name"))));
        }
        public static void LocationAction(object location, object targets)
        {
            try { StartAction(-1, "地点操作", "使用" + LocationName(location) + Selections(targets)); }
            catch (Exception e) { Warn(e); StartAction(-1, "地点操作", "使用地点"); }
        }

        private static string Slot(object p)
        { return (1 + Convert.ToInt32(Get(p, "x")) + 2 * Convert.ToInt32(Get(p, "y"))) + " 号格"; }

        public static void ItemAction(object slot, object targets)
        {
            try
            {
                string pos = Slot(slot);
                string item = Previous(-1, "背包 " + pos) ?? pos;
                int count = item.LastIndexOf(" ×", StringComparison.Ordinal);
                if (count >= 0) item = item.Substring(0,count);
                StartAction(-1, "道具操作", "使用" + item + Selections(targets));
            }
            catch (Exception e) { Warn(e); }
        }
        public static void ItemSwap(object first, object second)
        {
            try { StartAction(-1, "道具操作", "交换 " + Slot(first) + " 和 " + Slot(second)); }
            catch (Exception e) { Warn(e); }
        }
        public static void MoveBoat(object target)
        {
            try
            {
                string pos=Convert.ToString(target), at=At(pos);
                StartAction(-1, "航行", "驶向 " + pos + (at==pos?"":"  "+at));
                if(navigationPos==pos) Add(-1,"预计油耗",estimatedFuel.ToString(),false);
                navigationPos=null;
            }
            catch (Exception e) { Warn(e); }
        }
        public static void FinishCase()
        {
            try { StartAction(-1, "航行", "结束案件"); }
            catch (Exception e) { Warn(e); }
        }

        public static void EndAction()
        {
            try
            {
                if (action == null || Data == null) return;
                if (actor > 0 && string.IsNullOrEmpty(action.source)) action.source = DisplayName(actor);
                LinkEffects();
                bool effect = false;
                for (int i = action.sequence; i < Data.records.Count; ++i)
                {
                    var r = Data.records[i];
                    if (r.kind == "换牌" && r.address > 0 && r.source == "#" + r.address)
                        r.source = Label(r.address, DisplayName(r.address));
                    if (r.kind != "技能状态" && r.kind != "选择提示" && r.kind != "悬停高亮目标" && r.kind != "已显示关系连线" &&
                        r.kind != "当时身份说明" && r.kind != "当时身份补充说明") effect = true;
                }
                if (!effect && (action.kind == "技能操作" || action.kind == "地点操作" || action.kind == "道具操作"))
                    Add(actor, "技能结果", "未见效果", false);
                ++Revision;
            }
            catch (Exception e) { Warn(e); }
            finally { ResetAction(); Flush(); }
        }

        public static string Card(object card)
        {
            if (card == null) return "无";
            if (!Flag(card, "face_up")) return "牌背";
            if (Flag(card, "smudged")) return "小丑牌";
            object info = Get(card, "info");
            int value = Convert.ToInt32(Get(info, "value"));
            if (value < 1 || value > 13) return "未知牌";
            string suit;
            switch (Convert.ToString(Get(info, "suit")))
            {
                case "HEARTS": suit = "红桃"; break; case "DIAMONDS": suit = "方块"; break;
                case "CLUBS": suit = "梅花"; break; case "SPADES": suit = "黑桃"; break;
                default: return "未知牌";
            }
            return suit + (value == 1 ? "A" : value == 11 ? "J" : value == 12 ? "Q" : value == 13 ? "K" : value.ToString());
        }

        public static void ClearDraw() { nextRole = nextRelated = -1; nextSource = null; }
        // Called at the actual drawNewCards/replaceCard call site. This token
        // is consumed before callbacks can cause a second draw in the same turn.
        public static void MarkDraw(object issuer, string category, object detail)
        {
            ClearDraw();
            try
            {
                if (Data == null || loading) return;
                switch (category)
                {
                    case "角色":
                        nextRole = AddressOf(issuer);
                        nextSource = Label(nextRole, DisplayName(nextRole));
                        break;
                    case "地点": nextSource = LocationName(issuer); break;
                    case "死亡":
                        nextRelated = Equals(Call(detail,"getIsHidden"),true) ? -1 : AddressOf(detail);
                        nextSource = "规则·" + Plain(Convert.ToString(Get(issuer, "name"))) + (nextRelated > 0 ? "（#" + nextRelated + " 死亡）" : "");
                        break;
                    case "调查":
                        nextRelated = Convert.ToInt32(detail);
                        nextSource = "规则·" + Plain(Convert.ToString(Get(issuer, "name")));
                        break;
                }
            }
            catch (Exception e) { Warn(e); }
        }

        private static string Change(string side, string oldCard, string newCard)
        { return side + " " + oldCard + " → " + newCard; }

        public static void CardsChanged(object gameCase, object discarded, object drawn)
        {
            try
            {
                if (Data == null || !ReferenceEquals(activeCase, gameCase) || loading || !(discarded is IList old) || !(drawn is IList fresh) || fresh.Count == 0) return;
                string lf = null, lt = null, rf = null, rt = null;
                var lines = new List<string>();
                for (int i = 0; i < fresh.Count; ++i)
                {
                    // CasinoCard overloads == by value. A pre-set or loaded
                    // hand can draw the same value, so use reference identity.
                    bool left = ReferenceEquals(Get(gameCase, "left_card"), fresh[i]);
                    bool right = ReferenceEquals(Get(gameCase, "right_card"), fresh[i]);
                    if (fresh.Count == 2) { left = i == 0; right = !left; }
                    string before = i < old.Count ? Card(old[i]) : "无";
                    string after = Card(fresh[i]);
                    if (left) { lf = before; lt = after; lines.Add(Change("左", before, after)); }
                    else if (right) { rf = before; rt = after; lines.Add(Change("右", before, after)); }
                    else lines.Add(Change("手牌", before, after));
                }
                Record r = Add(nextRole, "换牌", string.Join("\n", lines.ToArray()), false);
                if (r == null) return;
                r.source = string.IsNullOrWhiteSpace(nextSource) ? "来源未明" : nextSource;
                r.related = nextRelated > 0 ? "#" + nextRelated : null;
                r.leftFrom = lf; r.leftTo = lt; r.rightFrom = rf; r.rightTo = rt;
                TraceDraw(r);
            }
            catch (Exception e) { Warn(e); }
            finally { ClearDraw(); }
        }
    }
}
