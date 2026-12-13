using System.Diagnostics;
using System.Text.Json;
using DuperyHistoryMod;
using UnityEngine.InputSystem;
using static DuperyHistoryMod.History;

class Program
{
    static int checks;
    static void Check(bool v, string name)
    {
        if (!v) throw new Exception("FAIL " + name);
        ++checks;
    }
    static Record Latest(string kind) => Data.records.Last(r=>r.kind==kind);
    static string All(int address=-1,string filter="全部",string text="") =>
        string.Join("\n",Journal(address,filter,text).Select(View));
    static string View(Section s) => s.title + "\n" + string.Join("\n",s.rows.Select(r=>r.tag+" "+r.body));
    static string FileOf(string id) => Path.Combine(Folder,id+".json");
    static string Stored() { Flush(); return File.ReadAllText(FileOf(Data.id)); }
    static Card C(string suit,int value)=>new Card{face_up=true,info=new Info{suit=suit,value=value}};
    static void Main(string[] args)
    {
        if (args.Length == 0) Environment.SetEnvironmentVariable("DUPERY_TEST_RUN",Guid.NewGuid().ToString("N"));
        if (args.Length == 3 && args[0] == "read")
        {
            OpenArchive(args[1]);
            Check(Data.records.Count == int.Parse(args[2]) && All().Contains("赌狗") && All().Contains("梅花6"),"cross process content");
            Console.WriteLine("PASS fresh process archive reload"); return;
        }
        IdentityAndPages();
        Casino();
        State();
        Investigations();
        PublicSignals();
        RuleSources();
        ChainLimits();
        Persistence();
        Console.WriteLine("PASS " + checks + " assertions in parent, plus a fresh process reload.");
    }
    static void IdentityAndPages()
    {
        var a = new object();
        Begin(a,false); Ready();
        var v = new Visual();
        Capture(v); Capture(v);
        Check(Data.records.Count==1,"dedup");
        v.current_dialogue="<color=red>第二句</color> <sprite name=\"s_heart\" color=#123456><sprite name=\"c_queen\">";
        Capture(v);
        Check(Latest("角色发言").text=="第二句 红桃Q","localized sprites");
        Snapshot(v); v.character_name.text="假面"; Snapshot(v);
        Check(!HasCards && All(-1,"全部","公开身份说明").Contains("公开身份说明"),"search visible descriptions from all");
        Check(Latest("可见身份").before=="初始身份","previous identity");
        v.character_name.text="新人"; Snapshot(v);
        Check(All(8).Contains("假面 → 新人"),"identity history");
        v.dead=v.role_data.Dead=true; v.current_dialogue="死亡文本";
        Capture(v); Snapshot(v);
        Check(!All().Contains("死亡文本") && All().Contains("死亡"),"death is not speech");
        Check(!Click(v,false),"right release");
        Check(!Press(v,new {button="Middle"}),"codex unaffected");
        Check(Press(v,new {button="Left"}),"page press");
        Check(Click(v,true)&&v.character_name.text.Contains("历史 1/")&&!v.text_box.text.Contains("历史"),"latest first, title only");
        string title=v.character_name.text,page=v.text_box.text;
        string all=FullHistory(v);
        Check(all.Contains("第一句")&&all.Contains("第二句")&&all.Contains("假面"),"hover completeness");
        Check(!all.Contains("历史 ")&&!v.character_name.text.Contains("历史 "),"hover no pager");
        HoverExit(v);
        Check(title==v.character_name.text,"restore counter");
        Snapshot(v);
        Check(!All().Contains("历史 "),"counter does not pollute recorded names");
        Check(Click(v,true)&&v.text_box.text!=page,"page backwards");
        RestorePage(v);
        Check(v.text_box.text=="死亡文本" && !v.character_name.text.Contains("历史"),"truth restores original");
        v.dead=false; v.role_data.Dead=false; v.ability_available=true;
        Check(!Click(v,true),"available ability");
        v.ability_available=false; Check(Click(v,true),"spent ability");
        v.truth_time=true; Check(!Click(v,true),"truth mode"); v.truth_time=false;
        v.hidden=true; Check(!Click(v,true),"hidden");
        v.hidden=false; v.override_click.is_some=true; Check(!Click(v,true),"target picker");
        v.override_click.is_some=false; v.investigated=false; Check(!Click(v,true),"first investigation");
        v.investigated=true; v.attempting_ability=true; Check(!Click(v,true),"ability in progress"); v.attempting_ability=false;
        v.attempting_investigation=true; Check(!Click(v,true),"investigation in progress"); v.attempting_investigation=false;
        Keyboard.current=new Keyboard(); Keyboard.current.shiftKey.isPressed=true;
        Check(!Click(v,true)&&!Press(v,new {button="Left"}),"shift");
        Keyboard.current=null;
        var killed = new Visual{address=3,dead=true,investigated=false,character_name=new Text{text="SECRET"}};
        Snapshot(killed);
        Check(!All(3).Contains("SECRET")&&All(3).Contains("死亡"),"unopened death");
        var obscured = new Visual{address=2,obscured=true,character_name=new Text{text="SECRET"},current_dialogue="■■7"};
        Snapshot(obscured); Capture(obscured);
        Check(!All(2).Contains("SECRET")&&All(2).Contains("被遮蔽")&&All(2).Contains("7"),"obscured only visible text");
        obscured.obscured=false; obscured.character_name.text="治疗师"; Snapshot(obscured);
        Check(All(2).Contains("遮蔽解除"),"unobscure");
        v.hidden=true; Snapshot(v); v.hidden=false; Snapshot(v);
        Check(All(8).Contains("重新出现"),"return after disappearing");
        object line=new object();
        int before=Data.records.Count;
        RegisterLine(line,"(1,2)","(3,4)","RED"); FocusCharacter(v,true); EndHover();
        Check(before==Data.records.Count,"private line and idle focus ignored");
        BeginHover(10); FocusCharacter(v,true); v.hidden=true; FocusCharacter(v,true); v.hidden=false;
        FocusCharacter(new Visual{address=12},false); EndHover();
        Check(Latest("悬停高亮目标").text=="#8","actual focus only");
        BeginLines(v.role_data); DrawLine(line); EndLines();
        Check(All(8,"线索").Contains("红线 (1,2) → (3,4)"),"visible relation");
        Check(!All(8,"发言").Contains("红线"),"speech filter");
        Action("INVESTIGATE",12);
        Add(12,"角色发言","我是 #12，目标是 #9"); Add(8,"角色发言","听到了 #12"); EndAction();
        var door = new Visual{investigated=false,address=9};
        Check(HasHistory(door) && FullHistory(door).Contains("目标是 #9") && !Press(door,new {button="Left"}) && !Click(door,true),"mentioned door preview never consumes investigation");
        door.hidden=true;
        Check(!HasHistory(door) && !HasHistory(new Visual{address=13,investigated=false}),"unmentioned and hidden doors left alone");
        Check(Journal(-1,"全部","#1").Count==0 && Journal(-1,"全部","#12").Count==1,"exact number query");
        Check(All(8,"发言").Contains("#8 新人") && All(8,"发言").Contains("听到了 #12"),"secondary actor number even when focused");
        v.current_dialogue="相邻<sprite name=\"adjacent\">获得筹码<sprite name=\"chip\">";
        Capture(v);
        Check(Latest("角色发言").text=="相邻获得筹码","adjacent text and sprite duplicates");
        v.current_dialogue="选择了方块 Q 和黑桃 10";
        Capture(v);
        Check(All(8,"发言","♦Q").Contains("方块Q") && All(8,"发言","黑桃 10").Contains("黑桃10"),"suit and whitespace queries");
    }

    static void Casino()
    {
        var g = new Payload { left_card=C("CLUBS",6),right_card=C("HEARTS",12),chips=80 };
        Begin(g,false);
        var snap=new Snap{payload=g};
        ObserveCase(snap); Ready();
        Check(All(-1,"手牌").Contains("左 梅花6")&&All().Contains("右 红桃Q"),"initial hand");
        Check(HasCards,"card filter applies");
        Check(Card(C("SPADES",13))=="黑桃K"&&Card(C("DIAMONDS",1))=="方块A"&&Card(C("HEARTS",11))=="红桃J","court cards and ace");
        Check(Card(new Card{face_up=false,smudged=true,info=null})=="牌背","face down before smudge, no read");
        Check(Card(new Card{face_up=true,smudged=true,info=null})=="小丑牌","joker before info");
        Check(Card(null)=="无","missing card");
        var visual=new Visual{address=1,current_dialogue="我弃掉了 #12 的牌",character_name=new Text{text="赌狗"}};
        var issuer=new Role{address=1,name="SECRET"};
        Action("INVESTIGATE",1);
        var old = new[]{g.left_card,g.right_card};
        g.left_card=C("DIAMONDS",5);g.right_card=C("HEARTS",11);
        MarkDraw(issuer,"角色",null);
        CardsChanged(g,old,new[]{g.left_card,g.right_card});
        var left=g.left_card;
        g.left_card=C("CLUBS",8);
        MarkDraw(new {name="左抽"},"调查",1);
        CardsChanged(g,new[]{left},new[]{g.left_card});
        g.chips=78; ObserveCase(snap); Capture(visual); Snapshot(visual); EndAction();
        var rows=Data.records.Where(r=>r.kind=="换牌").ToList();
        Check(rows.Count==2&&rows.All(r=>r.step==1&&r.operationSource==1),"two actual draws in a single step");
        Check(rows[0].source=="#1 赌狗"&&rows[1].source=="规则·左抽","issuer vs action");
        Check(rows[0].leftFrom=="梅花6"&&rows[0].rightFrom=="红桃Q"&&rows[0].rightTo=="红桃J","before and after pair");
        Check(rows[0].leftTo==rows[1].leftFrom&&rows[1].rightTo==null&&rows[1].leftTo=="梅花8","chained intermediate");
        Check(All(1,"手牌").IndexOf("赌狗") < All(1,"手牌").IndexOf("左抽"),"inside group forward order");
        Check(All(1).Contains("80 → 78")&&!All(1,"手牌").Contains("筹码"),"resource diffs and filtering");
        Check(All(12,"发言").Contains("#12")&&!All(2,"发言").Contains("#12"),"exact mentions");
        Check(FullHistory(visual).Contains("梅花6 → 方块5"),"cards on character hover");
        Check(View(AtStep(0)).Contains("梅花6")&&!View(AtStep(0)).Contains("#1 赌狗"),"no future role at step zero");
        Check(View(AtStep(1)).Contains("梅花8")&&View(AtStep(1)).Contains("78"),"state after action");
        Check(View(AtStep(1)).Contains("左 梅花6 → 方块5")&&View(AtStep(1)).Contains("规则·左抽")&&View(AtStep(1)).Contains("换后"),"drilldown with sequential changes and final hand");
        Check(AtStep(-1)==null&&AtStep(999)==null,"step bounds");
        Check(Journal(-1,"手牌","梅花6").Count==2&&Journal(1,"发言","不存在").Count==0,"query");
        Check(!Stored().Contains("SECRET"),"true role never serialized");
        var target=new CardTarget{card_picked=g.right_card};
        Ability(2,new object[]{target, new {address=9}});
        target.card_picked=g.left_card;
        Check(Latest("技能操作").text.Contains("右 红桃J、#9"),"original targets frozen");
        left=g.left_card; g.left_card=C("SPADES",9);
        MarkDraw(new Role{address=2},"角色",null); CardsChanged(g,new[]{left},new[]{g.left_card});
        ObserveCase(snap); EndAction();
        Check(Latest("换牌").leftFrom=="梅花8"&&Latest("换牌").rightFrom==null,"actual outcome may differ from selection");
        Check(All(2,"技能").Contains("左 梅花8")&&All(9).Contains("右 红桃J"),"target and actor histories");
        Check(Journal()[0].step==2,"newest action first");
        LocationAction(new Place(),new object[]{});
        var oldRight=g.right_card; g.right_card=C("SPADES",9);
        MarkDraw(new Place(),"地点",null); CardsChanged(g,new[]{oldRight},new[]{g.right_card});
        ObserveCase(snap); EndAction();
        Check(Latest("换牌").rightFrom=="红桃J"&&Latest("换牌").rightTo=="黑桃9"&&Latest("换牌").source=="洗牌机","location and equal left/right identity");
        Check(Latest("换牌").operationSource==-1&&!Stored().Contains("SECRET"),"no location disguise leak");
        Ability(7,new int[]{3});
        for(int n=0;n<2;n++)
        {
            oldRight=g.right_card; g.right_card=C("SPADES",9);
            MarkDraw(new {name="读心术"},"死亡",new Role{address=3});
            CardsChanged(g,new[]{oldRight},new[]{g.right_card});
        }
        Add(3,"状态","已死亡 / 未逮捕 / 信息可见"); EndAction();
        Check(Latest("换牌").source.Contains("#3 死亡")&&Latest("换牌").operationSource==7,"death rule linked to victim and origin");
        Check(Data.records.Count(r=>r.step==4&&r.rightFrom=="黑桃9"&&r.rightTo=="黑桃9")==2,"duplicate value redraw not lost");
        Check(All(3,"手牌").Contains("读心术")&&All(7).Contains("#3 死亡"),"linked roles");
        Action("ABILITY",8); EndAction();
        Check(Latest("技能结果").text=="未见效果","targetless no visible effect");
        int count=Data.records.Count;
        CardsChanged(new object(),old,new[]{g.left_card,g.right_card});
        Check(Data.records.Count==count,"no other case draws");
        var hidden=new Card{face_up=false,info=new Info{suit="SPADES",value=13}};
        Ability(5,new object[]{new CardTarget{card_picked=hidden}});
        MarkDraw(new Role{address=5},"角色",null);
        g.right_card=new Card{face_up=true,smudged=true,info=hidden.info};
        CardsChanged(g,new[]{hidden},new[]{g.right_card}); ObserveCase(snap); EndAction();
        Check(!Stored().Contains("黑桃K")&&All(5).Contains("牌背 → 小丑牌"),"private cards never stored");
        var id=Data.id;
        var fresh=Process.Start(new ProcessStartInfo("dotnet") { ArgumentList={typeof(Program).Assembly.Location,"read",id,Data.records.Count.ToString()},UseShellExecute=false });
        fresh.WaitForExit();
        Check(fresh.ExitCode==0,"fresh process");
        OpenArchive(id);
        Check(Data.records.Exists(r=>r.source=="#1 赌狗"&&r.leftFrom=="梅花6"),"structured draw restored");
    }
    static void State()
    {
        Begin(new object(),false); Ready();
        ObserveCase(new { payload=new{chips_hidden=true,chips=45599,left_card=C("CLUBS",8),right_card=C("HEARTS",6)}});
        Check(Latest("筹码").text=="隐藏"&&!Stored().Contains("45599"),"chip total masked");
        ChipChange(new {previous_hidden=true,last_text=new Text()},-3);
        Check(All(-1,"资源").Contains("-3"),"visible chip delta");
        var panel=new {payload=new{reputation=49255,hour_passed=7333},visual_hours_passed=8,reputation_hidden=true};
        ObserveCase(panel);
        Check(Latest("声望").text=="隐藏"&&Latest("时间进度").text=="8","public clock and reputation");
        Check(!Stored().Contains("49255")&&!Stored().Contains("7333"),"no concealed resources");
        MoveBoat(new Point{x=2,y=3});
        ObserveCase(new {payload=new {boat=new{fuel_hidden=false,visual_fuel=4,fuel=999,position="(2, 3)"}}}); EndAction();
        Check(All().Contains("驶向 (2, 3)")&&Latest("燃料").text=="4","boat and visual fuel");
        ObserveCase(new {payload=new {boat=new{fuel_hidden=true,visual_fuel=999,position="(2, 3)"}}});
        Check(Latest("燃料").text=="隐藏","concealed fuel");
        var slot = new {position=new Point(),item=new Maybe{is_some=true,value=new{name="手套",uses_per_case=2,uses_remaining=1}}};
        var pouch = new {payload=new{current_health=4,max_health=6,pouch=new{all_slots=new[]{slot},item_info=new[]{"侦查结果"}}}};
        ObservePouch(pouch); ObservePouch(pouch);
        Check(Data.records.Count(r=>r.kind=="生命")==1&&Latest("生命").text=="4/6","asynchronous pouch refresh dedup");
        Check(All().Contains("手套 ×1")&&All().Contains("侦查结果"),"item inventory and hints");
        ItemAction(new Point(),new[]{12});
        var spent = new {position=new Point(),item=new Maybe{is_some=true,value=new{name="手套",uses_per_case=-1,uses_remaining=0}}};
        ObservePouch(new {payload=new{current_health=4,max_health=6,pouch=new{all_slots=new[]{spent},item_info=new[]{"侦查结果","#12 属于老实人"}}}});
        EndAction();
        Check(All(12).Contains("手套 ×1 → 手套 ×0") && !All(12).Contains("侦查结果") && All(12).Contains("#12 属于老实人"),"targeted item effects with lifetime uses and only new clues");
        Check(View(AtStep(LastStep)).Contains("侦查结果\n#12 属于老实人"),"full prior item clues in snapshot");
        ItemAction(new Point(),new[]{4}); EndAction(); Check(All().Contains("使用手套"),"item use");
        ItemSwap(new Point{x=0},new Point{x=1}); EndAction(); Check(All().Contains("交换 1 号格 和 2 号格"),"item swap");
        FinishCase(); Outcome(new {case_end_text=new Text{text="任务完成"}},true); EndAction();
        Check(All().Contains("任务完成")&&All().Contains("结束案件"),"outcome");
        ObserveClue(new {explain_string="<b>左抽</b>\n弃左牌"}); ObserveClue(new {explain_string="左抽\n弃左牌"});
        Check(Data.records.Count(r=>r.kind=="案件线索")==1,"clue repeated setup");
        LocationUpdate(new{is_shuffler_open=true,last_cost=3}); LocationUpdate(new{is_shuffler_open=false,last_cost=3});
        Check(All().Contains("3 筹码 → 已关闭"),"shuffler status");
        Gavel(true); Gavel(false); Ring(true); Ring(false);
        Check(Data.records.Count(r=>r.kind=="法槌")==2&&Data.records.Count(r=>r.kind=="钟楼")==1,"visible effects");
    }

    static void Investigations()
    {
        Begin(new object(),false); Ready();
        Role role=new Role{role="CHATTER_BOX",Investigated=false};
        var h=new Handler(); var clock=(ClockPayload)h.last_snap.payload;
        h.last_snap.address_occupents[8]=role; clock.hour_passed=5;
        Action("INVESTIGATE",8); BeforeInvestigation(h,"INVESTIGATE",8);
        role.Investigated=true;clock.hour_passed=9;AfterInvestigation(h); EndAction();
        Check(Latest("亲自调查用时").text=="表盘变化 4 小时"&&All(8).Contains("4 小时"),"chatter total");
        int count=Data.records.Count;
        AfterInvestigation(h); BeforeInvestigation(h,"INVESTIGATE",8); AfterInvestigation(h);
        Check(Data.records.Count==count,"no accidental repeat");
        role.Investigated=false; BeforeInvestigation(h,"ABILITY",8); role.Investigated=true;AfterInvestigation(h);
        Check(Data.records.Count==count,"indirect reveal");
        role.Investigated=false; BeforeInvestigation(h,"INVESTIGATE",8); role.Investigated=true;role.Obscured=true;AfterInvestigation(h);
        Check(Data.records.Count==count,"obscured chatter");
        role.Investigated=role.Obscured=false;BeforeInvestigation(h,"INVESTIGATE",8); role.Investigated=true;clock.hour_passed+=2;AfterInvestigation(h);
        Check(Latest("亲自调查用时").text=="表盘变化 2 小时","base-only chatter");
    }
    static void PublicSignals()
    {
        var game=new object();
        Begin(game,false);
        var door=new Visual{investigated=false,address=4};
        var hidden=new Visual{investigated=false,address=12,hidden=true};
        Snapshot(door); Snapshot(hidden);
        ObserveRule(new {explain_string="左抽\n每次调查都弃掉左手的牌"},true);
        ObserveRule(new {explain_string="在场\n记者在场"},false);
        SuspectsShown(new {suspects=new object[0]});
        Ready();
        Check(!HasHistory(door)&&!All().Contains("SECRET")&&!View(AtStep(0)).Contains("#12"),"no new doors before reveal");
        Check(All().Contains("左抽")&&!All().Contains("每次调查都") && All(-1,"规则").Contains("每次调查都") && All(-1,"线索").Contains("记者在场")&&!All(-1,"规则").Contains("记者在场"),"rules versus clues");
        Check(All(-1,"全部","弃掉").Contains("每次调查都")&&!All(-1,"全部","弃掉").Contains("记者在场"),"keyword search expands matching detail only");
        Action("INVESTIGATE",4); Snapshot(door); EndAction();
        Check(All(4).Contains("调查受阻"),"door didn't open");
        Action("ARREST",4); Snapshot(door); EndAction();
        Check(All(4,"状态").Contains("未能逮捕"),"failed arrest");
        Navigation(new {grid_pos="(2, 3)"}, 6); MoveBoat("(2, 3)"); hidden.hidden=false; Snapshot(hidden);
        FuelGauge(new {hidden_previously=false,previous_diff_to_home=1});
        SuspectsShown(new {suspects=new[]{new {indented=false,character_name=new Text{text="猎犬"}}, new {indented=true,character_name=new Text{text="猎人"}}}});
        EndAction();
        Check(All(12).Contains("出现") && !View(AtStep(2)).Contains("#12"),"dredge after visible only");
        Check(All(-1,"地点").Contains("6 燃料") && View(AtStep(3)).Contains("黄色警示"),"shown boat preview and gauge");
        Check(All().Contains("新增 猎犬") && !All().Contains("猎人") && All(-1,"线索").Contains("猎犬 → 猎人"),"suspect changes and possible transformation");
        MoveBoat("(1, 1)"); EndAction();
        Check(Data.records.Count(r=>r.kind=="预计油耗")==1,"stale estimate cleared");
        Prompt("选择一人"); BeginChoices(4); FocusCharacter(hidden,true); FocusCharacter(new Visual{hidden=true,address=13},true); EndChoices();CancelChoices();
        Check(All(4,"技能").Contains("已取消")&&!All(4).Contains("选择一人") && LastStep==4,"cancelled preview compact");
        Prompt("选择相邻"); BeginChoices(4); FocusCharacter(hidden,true);EndChoices();
        Ability(4,new[]{12});EndAction();
        Check(All(4,"技能").Contains("选择相邻") && All(4,"技能").Contains("高亮 #12") && !All(4,"技能").Contains("#13") && Latest("技能结果").text=="未见效果","prompt is not an outcome");
        Check(!All(4).Contains("选择相邻") && All(4,"全部","选择相邻").Contains("高亮 #12"),"prompt searchable");
        ObserveCase(new {payload=new {reputation=5},reputation_comment=new Maybe{is_some=true,value="SECRET"}});
        Newspaper(new {headline_text=new Text{text="破案在即"}});
        Check(!Stored().Contains("SECRET")&&All(-1,"线索").Contains("破案在即")&&!All().Contains("破案在即"),"actual newspaper only");
        LocationUpdate(new {ability_cost_text=new Text{text="花 15 筹码"}});
        LocationUpdate(new {info_state=true,info_text=new Text{text="2 人玩过"}});
        Check(All(-1,"地点").Contains("15 筹码") && All(-1,"地点").Contains("2 人玩过"),"displayed price and outcome");
        ClockSignal(new{ring_runner=new{is_running=false}},false);
        Check(!All().Contains("停钟"),"no fake bell stop");
        Ring(true);ClockSignal(new{ring_runner=new{is_running=true}},false);
        Check(All(-1,"地点").Contains("停钟"),"bell stopped");
        NewItem(new{name="金币"},false);DiscardItem();DiscardItem();
        Check(Data.records.Count(r=>r.kind=="舍弃道具")==1,"one discard");
        EndClue(new{clue_text=new Text{text="线索已解锁"}});
        Check(All(-1,"线索").Contains("线索已解锁"),"popup captured");
        var entity=new {address=4,truth_time=true,showing_truth=true,dead=false,character_name=new Text{text="记者"},
          m_symbol_controller=new Maybe{is_some=true,value=new{gameObject=new{activeInHierarchy=true},tainted_symbol=new{gameObject=new{activeInHierarchy=true}}}}};
        int at=LastStep;
        Truth("真相文本",entity);TruthDetails(entity);
        Check(!View(AtStep(at)).Contains("被玷污") && View(AtStep(LastStep)).Contains("被玷污"),"shown truth symbol scoped");
        SwitchedText("解开遮蔽后的发言",entity);
        Check(All(4,"发言").Contains("解开遮蔽后的发言")&&!View(AtStep(at)).Contains("解开遮蔽后的发言"),"only revealed after switch");
        Begin(new object(),false);Ready();
        var h=new Handler(); var role=new Role{role="CHATTER_BOX",Investigated=false}; h.last_snap.address_occupents[8]=role;
        h.last_snap.shown=0;BeforeInvestigation(h,"INVESTIGATE",8);
        role.Investigated=true; ((ClockPayload)h.last_snap.payload).hour_passed=54823; AfterInvestigation(h);
        Check(!Stored().Contains("54823") && Latest("亲自调查用时").text.Contains("0 小时"),"use presented clock only");
    }
    static void RuleSources()
    {
        var g=new {boat=new object(),reputation_manager=new object(),left_card=C("HEARTS",12),right_card=C("SPADES",13)};
        Begin(g,false);
        var risk=new {name="风险回报",quirk_type="RISK_REWARD"};
        var pair=new {name="尊贵手牌",quirk_type="REGAL_HAND"};
        var sea=new {name="岩石浅滩",quirk_type="HARSH_WATERS"};
        var dread=new {name="致命恐惧",quirk_type="MORTAL_DREAD"};
        foreach(var rule in new[]{risk,pair,sea,dread}) ObserveRule(new {explain_string=rule.name+"\n规则正文"},true);
        Add(-1,"筹码","70");Add(-1,"声望","5");Add(-1,"燃料","10");Ready();
        Action("INVESTIGATE",1);
        void Money(int start,int end)
        {
            EnterEffect(g,"结算");Committed(g,"筹码",start,end);
            EnterEffect(risk,"规则");Committed(g,"筹码",end,end+(end-start));ExitEffect();ExitEffect();
        }
        EnterEffect(g,"结算");
        CardsChanged(g,new[]{C("CLUBS",6)},new[]{g.left_card});
        EnterEffect(pair,"规则");Money(70,100);ExitEffect();ExitEffect();
        Money(130,128);
        Add(-1,"当前手牌","左 红桃Q    右 黑桃K"); Add(-1,"筹码","126"); EndAction();
        Check(Latest("筹码").source=="规则·尊贵手牌、风险回报"&&All(-1,"规则").Contains("70 → 126"),"visible overlapping rule contributors");
        Check(!All(-1).Contains("规则·尊贵手牌")&&All(-1,"全部","尊贵手牌").Contains("70 → 126"),"resources concise and attribution searchable");
        var chain=Journal(-1,"连锁")[0];
        Check(chain.rows.Count==5 && chain.rows[2].tag=="2→3" && chain.rows[4].tag=="4→5","distinct rule repeats and parents");
        Check(View(chain).Contains("100 → 130") && !All().Contains("100 → 130"),"intermediate math behind detail only");
        Action("INVESTIGATE",2); Money(126,99111);Add(-1,"筹码","隐藏"); EndAction();
        Check(!Stored().Contains("99111"),"hidden intermediate not serialized");
        Check(Latest("筹码").source==null,"hidden chips no attributed amount");
        Action("INVESTIGATE",3); Add(-1,"筹码","55"); EndAction();
        Check(Latest("筹码").source==null,"new action clears attribution");
        var victim=new {address=6};
        MoveBoat("(1, 3)");Committed(g.boat,"燃料",10,8);
        EnterEffect(g,"打捞");Committed(victim,"隐藏",1,0);
        EnterEffect(sea,"规则");Committed(g.boat,"燃料",8,7);ExitEffect();
        KillAttempt(6);Committed(victim,"死亡",0,1);
        EnterEffect(dread,"规则");Committed(g.reputation_manager,"声望",5,4);ExitEffect();ExitEffect();
        Add(6,"出现","(1, 3)");Add(6,"状态","已死亡 / 未逮捕 / 信息可见");Add(-1,"燃料","7");Add(-1,"声望","4");EndAction();
        Check(Latest("燃料").source=="规则·岩石浅滩" && Latest("声望").source=="规则·致命恐惧","visible dredge and death changes");
        Check(All(6,"连锁","岩石浅滩").Contains("致命恐惧") && All(-1,"连锁","#6").Contains("打捞 #6"),"retain context on search and focus");
        MoveBoat("(1, 1)");EnterEffect(sea,"规则");Committed(g.boat,"燃料",7,6);ExitEffect();
        EnterEffect(dread,"规则");Committed(g.reputation_manager,"声望",4,3);ExitEffect();
        Add(-1,"燃料","6");Add(-1,"声望","3");EndAction();
        Check(Latest("燃料").source==null && Latest("声望").source==null,"no hidden deductions from rules");
        Action("INVESTIGATE",4); Money(55,65);Money(75,65);Money(55,55); EndAction();
        Check(Journal(-1,"连锁")[0].rows.Count==4 && All().Contains("收支抵消"),"zero net, zero write");
        var save=new Save();StampSave(save,g);string view=All(-1,"连锁");BeginCase(g,save);Ready();
        Check(All(-1,"连锁")==view,"reopen same order");
        Action("INVESTIGATE",5);
        EnterEffect(new Role{address=12,name="HIDDEN"},"角色");KillAttempt(7);Committed(new {address=7},"死亡",0,1);
        Add(7,"状态","已死亡 / 未逮捕 / 信息可见");EndAction();
        Check(All(-1,"连锁").Contains("来源未明  ·  #7 死亡") && !Stored().Contains("HIDDEN") && !All(-1,"连锁").Contains("#12"),"unknown source redaction");
        Action("INVESTIGATE",5);KillAttempt(7);Committed(new {address=7},"死亡",0,1);Committed(new {address=7},"死亡",1,0);EndAction();
        Check(Journal(-1,"连锁")[0].step<LastStep,"cancelled death omitted");
        Action("INVESTIGATE",4);Add(4,"可见身份","领航员");EndAction();
        MoveBoat("(2, 1)");Add(4,"角色发言","还差两步");EndAction();
        Action("ARREST",4);Add(4,"可见身份","鲨鱼");EndAction();
        Check(All(-1,"发言","领航员").Contains("还差两步")&&!All(-1,"发言","鲨鱼").Contains("还差两步"),"secondary speaker indexed with contemporaneous name");
        var v=new Visual{address=4,current_dialogue=""};
        Capture(v);
        Check(!View(AtStep(LastStep)).Contains("还差两步")&&All(4,"发言").Contains("发言已清空"),"blank speech clears the visible state");
        MoveBoat("(1, 2)");Add(4,"角色发言","风向变了");Add(4,"可见身份","水手"); EndAction();
        Check(All(-1,"发言","水手").Contains("风向变了")&&!All(-1,"发言","鲨鱼").Contains("风向变了"),"identity updates and speech in the same step");
    }
    static void ChainLimits()
    {
        var game=new {boat=new object(),reputation_manager=new object()};
        var informant=new Role{address=3,name="线人"};
        Begin(game,false);Add(-1,"筹码","25");Add(3,"可见身份","线人");Add(-1,"时间进度","0");Ready();
        Action("INVESTIGATE",7);EnterEffect(informant,"角色");ModifiedCost(0,2,"费用");ExitEffect();EndAction();
        Check(All(-1,"连锁").Contains("#3 线人  ·  费用修正 2 → 0"),"no-op versus real free investigation");
        Action("INVESTIGATE",1);EnterEffect(game,"调查");Committed(game,"时间进度",0,2);ExitEffect();
        Add(-1,"时间进度","2");EndAction();
        Check(Journal(-1,"连锁")[0].step==1 && All(-1,"资源").Contains("0 → 2"),"base charge kept out of chain");
        Action("INVESTIGATE",2);Committed(game,"时间进度",49865,49867);Add(-1,"时间进度","4");EndAction();
        Check(!Stored().Contains("49867") && Journal(-1,"连锁")[0].step==1,"modified clock protected");
        Action("INVESTIGATE",3);EnterEffect(game,"调查");Committed(game,"筹码",25,23);ExitEffect();
        Add(-1,"筹码","17");EndAction();
        Check(!All(-1,"连锁").Contains("25 → 23"),"unmatched meter not decomposed");
        Action("INVESTIGATE",5);EnterEffect(new Role{address=11,name="未知身份"},"角色");
        KillAttempt(7);Committed(new {address=7},"死亡",0,1);ExitEffect();
        Add(7,"状态","已死亡 / 未逮捕 / 信息可见");EndAction();
        int old=LastStep;
        Check(!Stored().Contains("未知身份"),"no private issuer in archive");
        var vis=new Visual{address=11,truth_time=true,character_name=new Text{text="未知身份"}};
        Truth("公开真相",vis);Truth("公开真相",vis);
        Check(Data.records.Count(r=>r.kind=="追溯")==1 && All(11,"连锁").Contains("#7 死亡") &&
            !View(AtStep(old)).Contains("未知身份"),"only post-truth attribution, once");
        Begin(game,false);Ready();Truth("公开真相",vis);
        Check(!Data.records.Exists(r=>r.kind=="追溯"),"new game drops pending attribution");
    }
    static void Persistence()
    {
        var game=new object();
        Begin(game,false); Ready();
        Action("INVESTIGATE",8);Add(8,"可见身份","记者");EndAction();
        var save=new Save();StampSave(save,game);
        Check(save.dupery_history_id==Data.id&&save.dupery_history_cursor==Data.records.Count,"cursor and id stamped");
        var other=new Save();StampSave(other,new object());Check(other.dupery_history_id==null,"other case not stamped");
        BeginCase(game,save); Ready();
        Check(Data.id==save.dupery_history_id&&Data.records.Count==2,"same save history");
        var revealed = new { previous_hidden=false,previous_chips=711 };
        RevealedChips(revealed);
        var location=new Role{name="隐藏的地点"};
        RevealedLocation(location,false);
        Check(!All().Contains("711") && !All().Contains("隐藏的地点"),"end game information before reveal ignored");
        var v=new Visual{truth_time=true,character_name=new Text{text="真实身份"}};
        Truth("<i>真相说明</i>",v);
        BeginTruth(); RevealedChips(revealed); RevealedLocation(location,true);
        Check(LastStep==2 && All().Contains("711") && !View(AtStep(1)).Contains("711") && !View(AtStep(2)).Contains("隐藏的地点"),"single truth step and no disguised location leak");
        RevealedLocation(location,false);
        SuspectsShown(new {suspects = new[]{new {indented=true,character_name=new Text{text="子类"}},new {indented=false,character_name=new Text{text="最终名单"}}}});
        Check(View(AtStep(2)).Contains("隐藏的地点") && View(AtStep(2)).Contains("最终名单") && !All().Contains("子类"),"revealed locations and displayed suspects");
        Check(All().Contains("真实身份 · 真相说明")&&!View(AtStep(1)).Contains("真实身份"),"truth scoped");
        BeginCase(game,save);Ready();
        Check(Data.id!=save.dupery_history_id&&!All().Contains("真实身份")&&All().Contains("记者"),"rewound save branches");
        Check(File.ReadAllText(FileOf(save.dupery_history_id)).Contains("真相说明"),"branch preserves later archive");
        string id=Data.id;
        Add(8,"角色发言","中文保存 ✓\n\\\"引号\""); Flush(); Add(8,"角色发言","第二句");Flush();
        File.WriteAllText(FileOf(id),"broken");
        OpenArchive(id);
        Check(Latest("角色发言").text=="中文保存 ✓\n\\\"引号\"","backup recovery");
        Flush(); OpenArchive(id);Check(Latest("角色发言").text.Contains("中文保存"),"recovery persists");
        Check(Directory.GetFiles(Folder,id+".json.original-*").Length>0,"damaged input retained");
        string legacy=Guid.NewGuid().ToString("N");
        File.WriteAllText(FileOf(legacy),"{\"version\":2,\"id\":\""+legacy+"\"}");
        BeginCase(game,new Save{dupery_history_id=legacy});Ready();
        Check(Notice.Contains("读档")&&Data.records.Count==1,"missing legacy list handled");
        Check(File.ReadAllText(Directory.GetFiles(Folder,legacy+".json.original-*").First()).Contains("\"version\":2"),"empty legacy file preserved");
        var oldId=Guid.NewGuid().ToString("N");
        File.WriteAllText(FileOf(oldId),JsonSerializer.Serialize(new {version=2,id=oldId,records=new[]{
            new {sequence=1,kind="操作",text="执行：INVESTIGATE",address=8},
            new {sequence=2,kind="角色发言",text="旧发言",address=8},
            new {sequence=3,kind="赌狗实际弃牌",text="左手：梅花6\n右手：方块8",address=8}}}));
        OpenArchive(oldId);
        Check(LastStep==1&&All(8).Contains("旧发言")&&All(8).Contains("梅花6"),"legacy archive migration");
        Check(!All(8).Contains("INVESTIGATE"),"legacy localized");
        BeginCase(game,new Save());Ready(); var noId=Data.id; BeginCase(game,new Save());Ready();
        Check(Data.id==noId&&noId.Length==64,"older game save without tag stable");
        Action("INVESTIGATE",8); Add(8,"可见身份","后续消息"); EndAction();
        BeginCase(game,new Save()); Ready();
        Check(Data.id!=noId && LastStep==0 && !All().Contains("后续消息") && File.ReadAllText(FileOf(noId)).Contains("后续消息"),"untagged old save cannot see later actions");
        Begin(new object(),false);Check(Data.records.Count==0&&Data.id!=noId,"fresh case isolation");
        bool rejected=false;try {OpenArchive("../../outside");} catch (ArgumentException) {rejected=true;}
        Check(rejected,"path validation");
    }
}
