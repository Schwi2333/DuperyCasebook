using System;
using System.Collections.Generic;

namespace DuperyHistoryMod
{
    public static partial class History
    {
        // Scratch objects live for one player operation. Never serialize owners,
        // raw targets, real dials, or anything merely visited by a broadcast.
        private sealed class EffectFrame
        {
            public EffectFrame outer;
            public object owner;
            public string kind, selection, modifiers;
            public int earlierStep;
            public Effect anchor;
        }
        private sealed class Effect
        {
            public Effect parent;
            public EffectFrame issuer;
            public string key, text, source, related, modifiers, laterRule;
            public int target, old, value, index;
            public Record draw;
            public bool resource, blocked, openHand;
        }
        private static EffectFrame frame;
        private sealed class Later
        {
            public object owner, tower;
            public int step, hour, address;
            public string text, rule;
        }
        private static readonly List<Later> deferred=new List<Later>(), bells=new List<Later>();
        private static void RevealSources(int n,string title)
        {
            if(string.IsNullOrEmpty(title))return;
            foreach(var note in deferred.FindAll(x=>x.rule!=null?x.address==n:AddressOf(x.owner)==n))
            {
                if(note.rule==null && Plain(Convert.ToString(Get(note.owner,"name")))!=title)continue;
                string text=(note.rule==null?Label(n,title):"逮捕 #"+n+"  ·  规则·"+note.rule)+"  ·  "+note.text;
                var row=Add(n,"追溯",text,false);
                row.source="第"+note.step+"步";
                row.related=string.Join(" ",ExtractNumbers(text,null));
                deferred.Remove(note);
            }
        }
        public static void ScheduledBell(object tower,int hour)
        {
            if(frame?.kind=="角色")bells.Add(new Later{tower=tower,owner=frame.owner,step=step,hour=hour});
        }
        public static void CheckBell(object tower,int hour)
        {
            if(frame==null || frame.outer?.kind!="地点")return;
            try
            {
                var schedule=Get(tower,"scheduled_rings") as System.Collections.IList;
                if(schedule==null || schedule.Count==0 || Convert.ToString(Get(schedule[0],"Item2"))!="GARGOYLE")return;
                var note=bells.Find(x=>ReferenceEquals(x.tower,tower) && x.hour==hour);
                if(note!=null){frame.owner=note.owner; frame.kind="角色";frame.earlierStep=note.step;bells.Remove(note);}
            }
            catch(Exception e){Warn(e);}
        }
        public static void MeterVisibility(string key)
        {
            if(frame!=null)Note("显隐").text=key;
        }
        private static object ActiveRule(string key)
        {
            if(Get(activeCase,"active_quirks") is System.Collections.IEnumerable rules)
                foreach(object rule in rules)if(Convert.ToString(Get(rule,"quirk_type"))==key)return rule;
            return null;
        }
        // These modifiers are read inside a role's branch, with no independent
        // rule callback. A successful test alone never creates an entry.
        public static void MarkerUsed(bool matched,object token)
        {
            if(!matched || frame?.kind!="角色")return;
            try
            {
                string key=Convert.ToString(token);
                switch(key)
                {
                    case "HAUNTED":
                        if(!Equals(Call(frame.owner,"getIsDead"),true) && !Equals(Call(frame.owner,"getIsArrested"),true))return;
                        break;
                    case "AGILE_FINGERS":case "VIOLENT_PIRACY":case "DEADLY_AIM":
                    case "MEDICAL_BREAKTHROUGH":case "SILENT_MUTINY":break;
                    default:return;
                }
                string name=Plain(Convert.ToString(Get(ActiveRule(key),"name")));
                if(name=="" || !Data.records.Exists(r=>r.kind=="案件线索" && FirstLine(r.text)==name))return;
                if(frame.modifiers==null)frame.modifiers="规则·"+name;
                else if(!frame.modifiers.Contains(name))frame.modifiers+="、"+name;
            }
            catch(Exception e){Warn(e);}
        }
        private static string WithModifiers(Effect e,string text)
        {
            return e.modifiers==null?text:text+"（"+e.modifiers+"）";
        }
        public static void SailDiscount(int delta)
        {
            if(frame==null || delta==0 || action.kind!="航行")return;
            try
            {
                object rule=ActiveRule("SAILBOAT");
                if(rule==null)return;
                EnterEffect(rule,"规则");
                try{ModifiedCost(delta,0,"油耗");}finally{ExitEffect();}
            }
            catch(Exception e){Warn(e);}
        }
        private static void CheckBlock(object role,int n)
        {
            if(frame==null || !Convert.ToString(Get(role,"blocking_investigation")).Contains("Quirk_DC") ||
                !Shown(Previous(-1,"当前手牌")))return;
            var rule=ActiveRule("DECISION_PARALYSIS");
            if(rule==null)return;
            EnterEffect(rule,"规则");
            try{Note("受阻",n);}finally{ExitEffect();}
        }
        public static void SuspectAdded(bool added,object role)
        {
            if(!added || frame==null || Origin().kind!="角色")return;
            try{ Note("名单").text=Target(new RoleChoice{role=role}); }
            catch(Exception e){Warn(e);}
        }
        private sealed class RoleChoice{public object role;}
        public static void ShufflerClosed()
        {
            if(frame!=null)Note("关机");
        }
        private static readonly List<Effect> pending = new List<Effect>();
        private static readonly Dictionary<string,string> initial = new Dictionary<string,string>();
        private static readonly string[] meters = {"筹码","声望","燃料","时间进度","生命"};
        private static void ResetEffects()
        {
            frame=null; pending.Clear(); initial.Clear();
        }
        private static void StartEffects()
        {
            ResetEffects();
            foreach(string key in meters) initial[key]=Previous(-1,key);
            frame=new EffectFrame{kind="操作"};
        }
        public static void EnterEffect(object owner,string kind)
        {
            if(frame==null) return;
            frame=new EffectFrame{outer=frame,owner=owner,kind=kind,anchor=frame.anchor};
        }
        public static void ExitEffect()
        {
            if(frame!=null && frame.outer!=null) frame=frame.outer;
        }
        private static EffectFrame Origin()
        {
            var f=frame;
            while(f!=null && (f.kind=="结算" || f.kind=="打捞" || f.kind=="航行" && f.outer.kind!="操作"))
                f=f.outer;
            return f;
        }
        private static Effect Note(string key,int target=-1,bool anchor=false)
        {
            var ev=new Effect{key=key,target=target,issuer=Origin(),parent=frame.anchor};
            ev.modifiers=ev.issuer.modifiers;
            pending.Add(ev);
            if(anchor)frame.anchor=ev;
            return ev;
        }
        public static void KillAttempt(int address)
        {
            if(frame!=null) Note("遇害",address,true);
        }
        public static void TriggeredPlace(object place)
        {
            if(frame==null)return;
            try
            {
                string kind=Convert.ToString(Get(place,"location_type"));
                if(kind=="CLOCK_TOWER")Note("钟楼",-1,true);
                if(kind=="NAVAL_MINE")Note("水雷",-1,true);
                if(kind=="BOMB")Note("地点变化").text=Convert.ToString(Call(place,"getBoardPosition"));
            }
            catch(Exception e){Warn(e);}
        }
        public static void Arrived(object position)
        {
            if(frame!=null)Note("船位",-1,true).text=Convert.ToString(position);
        }
        private static void TraceDraw(Record draw)
        {
            if(frame==null)return;
            var ev=Note("换牌",-1,true);
            ev.draw=draw;
            ev.openHand=Shown(Card(Get(activeCase,"left_card"))) && Shown(Card(Get(activeCase,"right_card")));
        }
        public static void RoleTouch(object role,string key)
        {
            if(frame==null || Origin().kind=="操作")return;
            try
            {
                int n=AddressOf(role);
                if(n>0)Note(key,n);
            }
            catch(Exception e){Warn(e);}
        }
        public static void Committed(object owner,string key,int old,int value)
        {
            if(frame==null || old==value)return;
            try
            {
                if(initial.ContainsKey(key))
                {
                    if((key=="筹码" || key=="时间进度" || key=="生命") && !ReferenceEquals(owner,activeCase))return;
                    if(key=="声望" && !ReferenceEquals(Get(activeCase,"reputation_manager"),owner))return;
                    if(key=="燃料" && !ReferenceEquals(Get(activeCase,"boat"),owner))return;
                    var ev=Note(key,-1,true);
                    ev.resource=true; ev.old=old; ev.value=value;
                    ev.blocked=Flag(owner,"chips_hidden") || Flag(owner,"fuel_hidden") || Flag(owner,"hidden_reputation");
                    return;
                }
                int n=key=="技能"?AddressOf(owner):Convert.ToInt32(Get(owner,"address"));
                if(n<1)return;
                if(key=="死亡" && value!=0 && frame.anchor?.key=="遇害" && frame.anchor.target==n)
                {
                    frame.anchor.value=1;
                    return;
                }
                if(key=="隐藏" && value==0 && frame.kind=="打捞")key="打捞";
                var change=Note(key,n,key=="打捞");
                change.value=value;
            }
            catch(Exception e){Warn(e);}
        }
        public static void BeginSelection(object targets)
        {
            if(frame==null)return;
            try{frame.selection=Selections(targets);}
            catch(Exception e){Warn(e);}
        }
        public static void ChangedSelection(object targets)
        {
            if(frame==null || frame.selection==null)return;
            try
            {
                string now=Selections(targets);
                if(now!=frame.selection && now.Length>0)
                {
                    var change=Note("改指");
                    change.text=now.Substring(5);
                    frame.outer.anchor=change;
                }
            }
            catch(Exception e){Warn(e);}
        }
        public static void ModifiedCost(int result,int previous,string key)
        {
            if(frame==null || result==previous)return;
            var ev=Note("修正");
            ev.text=key; ev.old=previous;ev.value=result;
        }

        private static bool Shown(string card)
        {
            return !string.IsNullOrEmpty(card) && card!="无" && !card.Contains("牌背") && !card.Contains("小丑") && !card.Contains("未知");
        }
        private static string Signed(int amount){return (amount>0?"+":"")+amount;}
        private static int? MeterValue(string text)
        {
            return text!=null && int.TryParse(text.Split('/')[0],out int amount)?(int?)amount:null;
        }
        private static string RootLabel()
        {
            if(action.kind=="技能操作")return Label(actor,action.source);
            if(action.kind=="航行")return action.text.StartsWith("驶向")?"航行":"结案";
            return action.text.Split(new[]{"  选了 "},StringSplitOptions.None)[0];
        }

        private static string PublicSource(Effect ev,List<Record> rows)
        {
            var f=ev.issuer;
            switch(f.kind)
            {
                case "角色":
                    int n=AddressOf(f.owner);
                    string name=DisplayName(n);
                    if(name.Length==0 || Plain(Convert.ToString(Get(f.owner,"name")))!=name)return null;
                    return WithModifiers(ev,Label(n,name)+(f.earlierStep>0 && f.earlierStep<step?"（第"+f.earlierStep+"步）":""));
                case "地点":
                    string pos=Convert.ToString(Call(f.owner,"getBoardPosition"));
                    if(!locationNames.TryGetValue(pos,out var shown) || shown!=LocationName(f.owner,true))return null;
                    return PlaceLabel(pos,shown);
                case "道具":
                    string item=Plain(Convert.ToString(Get(f.owner,"name")));
                    return item!="" && action.text.StartsWith("使用"+item)?item:null;
                case "规则":
                    string rule=Plain(Convert.ToString(Get(f.owner,"name")));
                    if(rule=="" || !Data.records.Exists(r=>r.kind=="案件线索" && FirstLine(r.text)==rule))return null;
                    string type=Convert.ToString(Get(f.owner,"quirk_type"));
                    switch(type)
                    {
                        case "DECISION_PARALYSIS": if(ev.key!="受阻")return null;break;
                        case "REGAL_HAND": case "DEADLY_ROYALS": case "POCKET_PAIR":
                            if(ev.parent?.draw==null || !Shown(ev.parent.draw.text))return null;
                            if(type!="DEADLY_ROYALS" && !ev.parent.openHand)return null;
                            break;
                        case "HARSH_WATERS": case "CRUEL_SEAS":
                            if(ev.parent?.key!="打捞" || ev.parent.text==null)return null;
                            break;
                        case "MORTAL_DREAD": case "SOUL_READ":
                            if(ev.parent?.key!="遇害" || ev.parent.text==null)return null;
                            break;
                        case "TICKING_CLOCK":
                            if(MeterValue(Previous(-1,"时间进度")).GetValueOrDefault()<24)return null;
                            break;
                        case "DRAW_LEFT": case "DRAW_RIGHT": case "RISK_REWARD": case "SAILBOAT": break;
                        case "VISIBLE_JUSTICE": case "INSIDER_LOYALTY": case "OUTSIDER_LOYALTY":
                        case "SHOT_IN_THE_DARK": case "REFUEL": case "GAMBLER_FALLACY":
                            if(action.text=="逮捕" && rows.Exists(r=>r.address==actor && r.kind=="状态" && Status(r).Contains("被逮捕")))
                                ev.laterRule=rule;
                            return null;
                        default: return null;
                    }
                    return "规则·"+rule;
                case "操作": return RootLabel();
                default: return f.kind;
            }
        }

        private static void VisibleEffect(Effect ev,List<Record> rows)
        {
            int n=ev.target;
            string who="#"+n;
            Record Row(string kind){return rows.Find(r=>r.address==n && r.kind==kind);}
            bool Has(string status){var r=Row("状态");return r!=null && Status(r).Contains(status);}
            switch(ev.key)
            {
                case "遇害": if(ev.value!=0 && Has("死亡"))ev.text=who+" 死亡";break;
                case "死亡":
                    if(ev.value==0 && Has("复活"))ev.text=who+" 复活";
                    if(ev.value!=0 && Has("死亡"))ev.text=who+" 死亡";break;
                case "调查":
                    if(ev.value!=0 && n!=actor && (Row("可见身份")!=null || Row("角色发言")!=null))ev.text="调查 "+who;
                    break;
                case "逮捕": if(Has("被逮捕"))ev.text=who+" 被逮捕";break;
                case "打捞": if(Row("出现")!=null || Has("重新出现"))ev.text="打捞 "+who;break;
                case "隐藏":
                    if(ev.value!=0 && Has("隐藏"))ev.text=who+" 隐藏";
                    if(ev.value==0 && (Row("出现")!=null || Has("重新出现")))ev.text=who+" 出现";break;
                case "遮蔽":
                    if(Has("被遮蔽"))ev.text=who+" 被遮蔽";
                    if(Has("遮蔽解除"))ev.text=who+" 解除遮蔽";break;
                case "技能":
                    var skill=Row("技能状态");
                    if(skill?.before!=null && skill.text=="技能可用" && ev.value==0)ev.text=who+" 恢复技能";
                    if(skill?.before!=null && skill.text=="无可用技能" && ev.value!=0 && n!=actor)ev.text=who+" 用尽技能";
                    break;
                case "受阻":if(Row("操作结果")?.text=="调查受阻")ev.text=who+" 调查受阻";break;
                case "发言":
                    var speech=Row("角色发言");
                    if(speech!=null && (n!=actor || speech.before!=null))
                        ev.text=who+" 更新发言"+(speech.text.Length<=28?"「"+speech.text+"」":"");
                    break;
                case "关机":if(Row("洗牌机")?.text=="已关闭")ev.text="洗牌机关闭";break;
                case "名单":
                    var suspects=Row("公开嫌疑名单");
                    ev.text=suspects?.before!=null && Array.IndexOf(suspects.text.Split('、'),ev.text)>=0 &&
                        Array.IndexOf(suspects.before.Split('、'),ev.text)<0?"嫌疑名单新增 "+ev.text:null;
                    break;
                case "身份":if(Row("可见身份")?.before!=null)ev.text=who+" "+Delta(Row("可见身份"));break;
                case "位置":if(Row("位置")?.before!=null)ev.text=who+" "+Delta(Row("位置"));break;
                case "船位":ev.text=Row("船位")?.text==ev.text?"抵达 "+ev.text:null;break;
                case "显隐":
                    var meter=Row(ev.text);
                    ev.text=meter?.before==null?null:meter.text=="隐藏"?meter.kind+" 隐藏":meter.before=="隐藏"?meter.kind+" 重新显示":null;
                    break;
                case "钟楼":if(rows.Exists(r=>r.kind=="钟楼" && r.text=="响钟"))ev.text="钟楼响钟";break;
                case "水雷":if(Row("水雷")!=null)ev.text="水雷引爆";break;
                case "地点变化":
                    var place=Row("地点 "+ev.text);
                    ev.text=place?.before==null?null:ev.text+" "+Delta(place);
                    break;
                case "换牌":ev.text=ev.draw.text.Replace("\n","    ");break;
            }
        }

        private static void Reconcile(List<Record> rows,string key)
        {
            var changes=pending.FindAll(e=>e.resource && e.key==key);
            if(changes.Count==0)return;
            int? start=MeterValue(initial[key]), end=MeterValue(Previous(-1,key));
            if(!start.HasValue || !end.HasValue)return;
            int current=start.Value;
            // Compare against the public meter, including fuel offsets. Do not
            // disclose a hidden reading or undo a modified clock.
            if(key=="时间进度" && current!=changes[0].old)return;
            int previous=changes[0].old;
            foreach(var e in changes)
            {
                if(e.old!=previous || e.blocked)return;
                previous=e.value;
                current+=e.value-e.old;
            }
            if(current!=end.Value)return;
            var sources=new List<string>();
            foreach(var e in changes)
                if(e.source!=null && e.source.StartsWith("规则·") && !sources.Contains(e.source.Substring(3)))sources.Add(e.source.Substring(3));
            string rules=sources.Count>0?"规则·"+string.Join("、",sources.ToArray()):null;
            if(changes.Exists(e=>e.source==null))
            {
                foreach(var e in changes)
                {
                    if(e.source!=null)continue;
                    string detail=WithModifiers(e,(key=="时间进度"?"时间":key)+" "+Signed(e.value-e.old));
                    foreach(var child in changes)
                        if(child.parent==e && child.source!=null && child.source.StartsWith("规则·"))
                            detail+=" → "+child.source+" "+Signed(child.value-child.old);
                    if(e.issuer.kind=="角色")
                        deferred.Add(new Later{step=step,owner=e.issuer.owner,text=detail});
                    else if(e.issuer.kind=="规则" && e.laterRule!=null)
                        deferred.Add(new Later{step=step,address=actor,rule=e.laterRule,text=detail});
                }
                var total=rows.FindLast(r=>r.kind==key);
                if(total!=null && start!=end)
                {
                    total.source=rules;
                    var summary=Note("合计");
                    summary.parent=null;summary.source="本步合计";
                    summary.text=(key=="时间进度"?"时间":key)+" "+Delta(total)+(rules==null?"":"  ·  "+rules);
                }
                return;
            }
            current=start.Value;
            foreach(var e in changes)
            {
                int delta=e.value-e.old;
                string label=key=="时间进度"?"时间":key;
                e.text=label+" "+current+" → "+(current+delta)+"  ("+Signed(delta)+")";
                current+=delta;
            }
            var row=rows.FindLast(r=>r.kind==key);
            if(row==null && start==end)
            {
                row=Add(-1,key,Previous(-1,key),false);
                row.before=initial[key];
                rows.Add(row);
            }
            if(row!=null && rules!=null)row.source=rules;
        }

        private static string PublicSelection(string value,List<Record> rows)
        {
            foreach(string token in value.Split('、'))
            {
                var number=ExactNumber.Match(token);
                if(number.Success)
                {
                    if(!int.TryParse(number.Groups[1].Value,out int id) || !rows.Exists(r=>r.address==id &&
                        (r.kind=="可见身份" || r.kind=="状态" || r.kind=="角色发言" || r.kind=="出现" || r.kind=="技能状态")))return null;
                }
                else if(!Shown(token) || !rows.Exists(r=>r.kind=="换牌" &&
                    ((token=="左 "+r.leftFrom && r.leftFrom!=null) || (token=="右 "+r.rightFrom && r.rightFrom!=null))))return null;
            }
            return "改为 "+value;
        }
        private static void LinkEffects()
        {
            if(pending.Count==0)return;
            var rows=Data.records.GetRange(action.sequence,Data.records.Count-action.sequence);
            foreach(var e in pending)
            {
                VisibleEffect(e,rows);
                e.source=PublicSource(e,rows);
                if(e.draw!=null)
                {
                    if(e.draw.address>0 && e.draw.source=="#"+e.draw.address)
                        e.draw.source=Label(e.draw.address,DisplayName(e.draw.address));
                    e.source=e.draw.source;
                }
            }
            foreach(string key in meters)Reconcile(rows,key);
            var seen=new HashSet<string>();
            // A lone base charge is already on the main page and in Resources.
            if(pending.FindAll(e=>e.text!=null).Count==1 && pending.Exists(e=>e.text!=null && e.resource &&
                (e.issuer.kind=="调查" || e.issuer.kind=="逮捕")))return;
            int index=0;
            foreach(var e in pending)
            {
                if(e.key=="改指")e.text=PublicSelection(e.text,rows);
                if(e.key=="修正")
                {
                    string meter=e.text=="费用"?"筹码":e.text=="油耗"?"燃料":e.text;
                    bool paid=pending.Exists(p=>p.resource && p.key==meter && p.text!=null);
                    bool free=e.text=="费用" && e.value==0 && e.old>0 && MeterValue(initial[meter]).HasValue &&
                        initial[meter]==Previous(-1,meter) && !pending.Exists(p=>p.resource && p.key==meter);
                    e.text=(paid||free) && e.source!=null?(e.text=="油耗"?"油耗 "+Signed(e.value):e.text+"修正 "+e.old+" → "+e.value):null;
                }
                if(string.IsNullOrEmpty(e.text) || (e.key=="改指" && e.source==null && e.text.Contains("、")))continue;
                if(e.target>0 && !seen.Add(e.text))continue;
                if(e.source==null && e.issuer.kind=="角色")
                    deferred.Add(new Later{step=step,owner=e.issuer.owner,text=WithModifiers(e,e.text)});
                var parent=e.parent;
                while(parent!=null && parent.index==0)parent=parent.parent;
                e.index=++index;
                string origin=e.source??"来源未明";
                if(e.key=="发言" && origin.StartsWith("#"+e.target+" "))e.text=e.text.Substring(("#"+e.target+" ").Length);
                string text=origin+"  ·  "+e.text;
                if(e.key=="水雷" && origin=="水雷")text=e.text;
                var line=Add(-1,"连锁",text,false);
                line.effectKind=e.key;
                line.source=(parent!=null?parent.index+"→":"")+index;
                e.related=string.Join(" ",ExtractNumbers(text,parent?.related));
                if(e.related.Length>0)line.related=e.related;
            }
        }
        private static string[] ExtractNumbers(string text,string prior)
        {
            var labels=new List<string>();
            if(!string.IsNullOrEmpty(prior))labels.AddRange(prior.Split(' '));
            foreach(System.Text.RegularExpressions.Match m in Mentions.Matches(text))
                if(!labels.Contains(m.Value))labels.Add(m.Value);
            return labels.ToArray();
        }
    }
}
