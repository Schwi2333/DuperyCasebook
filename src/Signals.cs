using System;
using System.Collections.Generic;
using System.Reflection;

namespace DuperyHistoryMod
{
    public static partial class History
    {
        private static string navigationPos, currentPrompt, hoverKind, offeredItem;
        private static int estimatedFuel, picker, lastLightStep;
        private static bool picking;
        private static readonly List<string> choices = new List<string>();
        private static readonly List<string> prompts = new List<string>();
        private static void ResetSignals()
        {
            navigationPos = currentPrompt = offeredItem = null;
            picker = lastLightStep = -1;
            picking = false;
            hoverKind = "悬停高亮目标";
            choices.Clear(); prompts.Clear();
        }
        private static string PlaceLabel(string pos, string name)
        {
            int matches=0;
            foreach(var n in locationNames.Values) if(n==name) ++matches;
            return matches>1 ? name+" "+pos : name;
        }
        public static void Navigation(object slot, int cost)
        {
            try { navigationPos=Convert.ToString(Get(slot,"grid_pos")); estimatedFuel=cost; }
            catch(Exception e){ Warn(e); }
        }
        public static void CannotFinish(object manager)
        {
            try
            {
                if (!Flag(Get(manager,"finish_menu"),"is_open") || !Flag(Get(manager,"finish_case_button"),"interactable") || Flag(manager,"has_arrested_role")) return;
                string t=TextOf(Get(manager,"cant_end_text"));
                if (Data==null || t.Length==0 || (Previous(-1,"返航提示")==t && Data.records.Exists(r=>r.step==step && r.kind=="返航提示"))) return;
                StartAction(-1,"航行","尝试结案"); Add(-1,"返航提示",t,false); EndAction();
            }
            catch(Exception e){ Warn(e); }
        }
        public static void FuelGauge(object manager)
        {
            try
            {
                if(Data==null || Flag(manager,"hidden_previously")) return;
                int level=Convert.ToInt32(Get(manager,"previous_diff_to_home"));
                string warning=level<=0?"红色警示":level<=2?"黄色警示":"正常";
                if(warning!="正常" || Previous(-1,"油表")!=null) Add(-1,"油表",warning);
            }
            catch(Exception e){ Warn(e); }
        }
        public static void Newspaper(object paper)
        {
            try { Add(-1,"报纸",TextOf(Get(paper,"headline_text"))); }
            catch(Exception e){ Warn(e); }
        }
        public static void Lights(object pattern)
        {
            try
            {
                if(Data==null || settingUp || action==null || lastLightStep==step || Convert.ToString(Get(GameType("SettingsHandler"),"casino_lights"))!="DEFAULT") return;
                string mode=Convert.ToString(pattern);
                string text=mode=="SWAP_FULL"?"同步闪烁":mode=="SWAP_HALF"?"交替闪烁":mode.StartsWith("CIRCLE")?"环形流动":"";
                if(text!=""){ Add(-1,"灯光",text,false); lastLightStep=step; }
            }
            catch(Exception e){ Warn(e); }
        }
        public static void EndClue(object menu)
        {
            try { Add(-1,"结案线索",TextOf(Get(menu,"clue_text"))); Flush(); }
            catch(Exception e){ Warn(e); }
        }
        public static void NewItem(object item, bool forced)
        {
            try
            {
                offeredItem=Plain(Convert.ToString(Get(item,"name")));
                Add(-1,"发现道具",offeredItem+(forced?"（必选）":""),false);
            }
            catch(Exception e){ Warn(e); }
        }
        public static void DiscardItem()
        {
            try { if(!string.IsNullOrEmpty(offeredItem)) Add(-1,"舍弃道具",offeredItem,false); offeredItem=null; }
            catch(Exception e){ Warn(e); }
        }
        public static void SuspectText(string written)
        {
            try
            {
                if(Data==null) return;
                string text=Plain(written);
                if (!Data.records.Exists(r=>r.kind=="查阅说明" && r.text==text)) Add(-1,"查阅说明",text,false);
            }
            catch(Exception e){ Warn(e); }
        }
        public static void Prompt(string text)
        {
            try { currentPrompt=Plain(text); }
            catch(Exception e){ Warn(e); }
        }
        public static void BeginChoices(int address)
        {
            picker=address; picking=true; choices.Clear();
        }
        public static void EndChoices()
        {
            try
            {
                picking=false;
                string t=currentPrompt??"";
                if(choices.Count>0)
                {
                    string names=string.Join("、",choices.ToArray());
                    if (choices.Count>=6 && choices.Count==addresses.Count-1 && picker>0) names="其余全部";
                    t+=(t==""?"":"  ")+"高亮 "+names;
                }
                if(t.Length>0) prompts.Add(t);
            }
            catch(Exception e){ Warn(e); }
            finally {currentPrompt=null; choices.Clear();}
        }
        public static void CancelChoices()
        {
            try
            {
                if(!loading && !settingUp && prompts.Count>0)
                {
                    string t=string.Join("\n",prompts.ToArray());
                    if(Previous(picker,"取消选择")!=t) Add(picker,"取消选择",t);
                }
            }
            catch(Exception e){ Warn(e); }
            finally {ClearChoices();}
        }
        private static void ClearChoices()
        {
            picker=-1; picking=false; choices.Clear(); prompts.Clear(); currentPrompt=null;
        }
        private static void CommitChoices(int who, string kind)
        {
            if ((kind=="技能操作" || kind=="道具操作" || kind=="地点操作") && picker==who && prompts.Count>0)
                Add(who,"选择提示",string.Join("\n",prompts.ToArray()),false);
            ClearChoices();
        }
        public static void HoverMode(object handler)
        {
            string name=(handler as Delegate)?.Method.Name;
            hoverKind=name=="checkEndHoverTruthFocus"?"真相高亮":name=="checkEndInfoHoverFocus"?"原话高亮":"悬停高亮目标";
        }
        public static void SwitchedText(string text, object visual)
        {
            try
            {
                if(!Flag(visual,"truth_time")) return;
                if(!Flag(visual,"showing_truth")) {Truth(text,visual); return;}
                int number=Convert.ToInt32(Get(visual,"address"));
                string said=Plain(text);
                if(said!=Previous(number,"角色发言") && !Flag(visual,"dead")) Add(number,"揭晓原话",said);
            }
            catch(Exception e){ Warn(e); }
        }
        public static void TruthDetails(object visual)
        {
            try
            {
                if(!Flag(visual,"truth_time")) return;
                int number=Convert.ToInt32(Get(visual,"address"));
                ReadIcon(visual,number);
                object holder=Get(visual,"m_symbol_controller");
                if(!Flag(holder,"is_some")) return;
                object panel=Get(holder,"value");
                if(!Flag(Get(panel,"gameObject"),"activeInHierarchy")) return;
                var symbols=new List<string>();
                void Symbol(string key,string label)
                {
                    if(Flag(Get(Get(panel,key+"_symbol"),"gameObject"),"activeInHierarchy")) symbols.Add(label);
                }
                Symbol("arrested","已逮捕");Symbol("tainted","被玷污");Symbol("dead","死亡");Symbol("obscured","被遮蔽");
                if(symbols.Count>0) Add(number,"结算标记",string.Join("、",symbols.ToArray()));
            }
            catch(Exception e){ Warn(e); }
        }

        // Match only actual on-screen colours, without reading alignment.
        private static void ReadIcon(object visual,int address)
        {
            object icon=Get(visual,"icon"), palette=Get(visual,"roles_visuals_so");
            if(palette==null || !Flag(Get(icon,"gameObject"),"activeInHierarchy")) return;
            object colour=Get(icon,"color"), ink=Get(Get(visual,"character_name"),"color");
            MethodInfo get=palette.GetType().GetMethod("getClassificationData",Flags);
            if(get==null || colour==null || ink==null) return;
            string picture="",title="";
            foreach (object key in Enum.GetValues(get.GetParameters()[0].ParameterType))
            {
                object swatch=get.Invoke(palette,new[]{key});
                if(Equals(colour,Get(swatch,"class_colour"))) picture=ClassName(key.ToString());
                if(Equals(ink,Get(swatch,"role_text_colour"))) title=ClassName(key.ToString());
            }
            string Ink(string kind){return kind=="老实人"?"蓝":kind=="爪牙"?"红":kind=="搅局者"?"金":"紫";}
            if(picture!="" && title!="" && (picture!=title || Previous(address,"图标")!=null))
                Add(address,"图标",picture==title?"与名称同色":Ink(picture)+"色图标 · "+Ink(title)+"色名称");
        }
        public static void ObserveVisual(object visual,object snapshot)
        {
            Snapshot(visual,snapshot);
        }
        private static string Description(object role,object snapshot)
        {
            if(Get(snapshot,"casino_payload")!=null)
            {
                var method=role.GetType().GetMethod("getCaseDescription",Flags);
                if(method!=null) return Plain(Convert.ToString(method.Invoke(role,new[]{snapshot})));
            }
            return Plain(Convert.ToString(Get(role,"description")));
        }
    }
}
