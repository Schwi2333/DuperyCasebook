using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace DuperyCasebook
{
    internal static class GamePatch
    {
        private static int CountFor(this Dictionary<string,int> counts, string key)
            => counts.TryGetValue(key, out var count) ? count : 0;

        // Only read the verified local game as data. Never load it into the installer.
        internal static byte[] Apply(byte[] originalBytes, byte[] mod, string managed)
        {
            if (Package.Hash(originalBytes) != Package.Original)
                throw new InvalidDataException("游戏主文件与受支持的版本不匹配。");
            using var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(managed);
            using var game = AssemblyDefinition.ReadAssembly(new MemoryStream(originalBytes), new ReaderParameters { AssemblyResolver = resolver });
            using var helper = AssemblyDefinition.ReadAssembly(new MemoryStream(mod));
            var module = game.MainModule;
            var history = helper.MainModule.Types.Single(t => t.FullName == "DuperyHistoryMod.History");
            var modified = new HashSet<MethodDefinition>();
            var imports = new Dictionary<string, MethodReference>();
            var expectedCalls = new Dictionary<string, int>();
            Instruction Hook(string name)
            {
                if (!imports.TryGetValue(name, out var method))
                    imports[name] = method = module.ImportReference(history.Methods.Single(m => m.Name == name && m.IsStatic && m.IsPublic));
                expectedCalls[name] = expectedCalls.CountFor(name) + 1;
                return Instruction.Create(OpCodes.Call, method);
            }
            MethodDefinition Method(string type, string name, int? count = null) =>
                module.GetType(type).Methods.Single(m => m.Name == name && (count == null || m.Parameters.Count == count));
            Instruction Arg(int index) => Instruction.Create(index switch {
                0 => OpCodes.Ldarg_0, 1 => OpCodes.Ldarg_1, 2 => OpCodes.Ldarg_2, 3 => OpCodes.Ldarg_3, _ => throw new Exception("arg")
            });
            Instruction Box(MethodDefinition m, int index) => Instruction.Create(OpCodes.Box, m.Parameters[index-1].ParameterType);
            Instruction Dup() => Instruction.Create(OpCodes.Dup);
            void Prefix(MethodDefinition method, params Instruction[] code)
            {
                var il = method.Body.GetILProcessor(); var first = method.Body.Instructions[0];
                foreach (var i in code) il.InsertBefore(first, i);
                modified.Add(method);
            }
            void InsertAfter(MethodDefinition method, Instruction at, params Instruction[] code)
            {
                var il = method.Body.GetILProcessor();
                foreach (var i in code) { il.InsertAfter(at, i); at = i; }
                modified.Add(method);
            }
            void Postfix(MethodDefinition method, Func<Instruction[]> code)
            {
                foreach (var ret in method.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToArray())
                {
                    ret.OpCode = OpCodes.Nop;
                    InsertAfter(method, ret, code().Concat(new[] { Instruction.Create(OpCodes.Ret) }).ToArray());
                }
            }
            const string visual = "Visual.CharacterVisual", handler = "CaseHandler", world = "Visual.GameVisualManager";
            void Guard(string methodName, string hook)
            {
                var m = Method(visual, methodName);
                Prefix(m, Arg(0), Arg(1), Hook(hook), Instruction.Create(OpCodes.Brfalse, m.Body.Instructions[0]), Instruction.Create(OpCodes.Ret));
            }

            var saveType = module.GetType("Save.CaseSave");
            saveType.Fields.Add(new FieldDefinition("dupery_history_id", FieldAttributes.Public, module.TypeSystem.String));
            saveType.Fields.Add(new FieldDefinition("dupery_history_cursor", FieldAttributes.Public, module.TypeSystem.Int32));
            Postfix(Method("Case", "toSave"), () => new[] { Dup(), Arg(0), Hook("StampSave") });
            Prefix(Method(handler, "startCase"), Arg(1), Arg(2), Hook("Begin"));
            Prefix(Method(handler, "onCaseSetUp"), Hook("Ready"));
            // The game stamps and saves inside onInteraction. Commit the whole visual step first.
            Prefix(Method(handler, "onInteraction"), Hook("EndAction"));
            var setup = Method(world, "setUpWorld");
            Prefix(setup, Arg(3), Hook("ObserveCase"));
            Postfix(setup, () => new[] { Arg(0), Hook("Attach") });
            Prefix(Method(world, "renewWorld"), Arg(1), Hook("ObserveCase"));
            Postfix(Method("Visual.BackAlleysRegionWorldManager", "renewRegionWorld"), () => new[] { Arg(1), Hook("ObservePouch") });
            var quirkSetup = module.GetType("Visual.CaseQuirkVisual").Methods.Where(m=>m.Name=="setUp").ToList();
            if (quirkSetup.Count!=2) throw new Exception("Quirk presentation changed");
            foreach(var method in quirkSetup)
                Postfix(method,()=>new[]{Arg(0),Instruction.Create(method.Parameters[0].ParameterType.Name=="CaseQuirkData"?OpCodes.Ldc_I4_1:OpCodes.Ldc_I4_0),Hook("ObserveRule")});
            foreach(var method in new[]{"setUp","checkAddSuspects"})
                Postfix(Method("Visual.SuspectListVisualManager",method),()=>new[]{Arg(0),Hook("SuspectsShown")});
            Prefix(Method("Visual.SuspectExplanationManager","explainText"),Arg(2),Hook("SuspectText"));
            Postfix(Method("Visual.ClueObtainedMenu","onMenuOpening"),()=>new[]{Arg(0),Hook("EndClue")});
            Postfix(Method("Visual.ReputationVisualManager","addNewspaperToStack"),()=>new[]{Dup(),Hook("Newspaper")});
            Postfix(Method("Visual.NavigationVisualHelper","checkDestination"),()=>new[]{Arg(1),Arg(3),Hook("Navigation")});
            Postfix(Method("Visual.FuelVisualManager","setText"),()=>new[]{Arg(0),Hook("FuelGauge")});
            Prefix(Method("Visual.DocksRegionWorldManager","finishCase"),Arg(0),Hook("CannotFinish"));
            var flash = Method("Visual.CasinoLightsManager","playPattern");
            Prefix(flash,Arg(1),Box(flash,1),Hook("Lights"));
            Postfix(Method("Visual.BackAlleysNewItemVisualManager","open"),()=>new[]{Arg(1),Arg(2),Hook("NewItem")});
            Prefix(Method("Visual.BackAlleysNewItemVisualManager","onDiscard"),Hook("DiscardItem"));
            Prefix(Method("Visual.GameInstructionsManager","setInstructions"),Arg(1),Hook("Prompt"));
            var highlight=Method("Visual.BoardVisualManager","abilityHighlight");
            Prefix(highlight,Arg(1),Hook("BeginChoices"));
            Postfix(highlight,()=>new[]{Hook("EndChoices")});
            Prefix(Method("Visual.AbilityVisualManager","cancelSelection"),Hook("CancelChoices"));
            Postfix(Method("Visual.CaseEndVisualManager", "onCaseEnd"), () => new[] { Arg(0), Arg(2), Hook("Outcome") });
            Prefix(Method(world, "revealTruth"), Hook("BeginTruth"));
            Postfix(Method("Visual.CasinoChipsManager", "revealTruth"), () => new[] { Arg(0), Hook("RevealedChips") });
            Postfix(Method("Visual.SuspectListVisualManager","revealAllSuspects"), () => new[] { Arg(0), Hook("SuspectsShown") });
            var createLocation = Method("Visual.BoardVisualManager","createLocationAtPosition",4);
            Postfix(createLocation, () => new[] { Arg(1), Instruction.Create(OpCodes.Ldarg,createLocation.Parameters[3]), Hook("RevealedLocation") });
            foreach (var type in new[]{"CardShufflerVisual", "NavalMineVisual", "SlotMachineVisual"})
                Postfix(Method("Visual." + type, "renew"), () => new[] { Arg(0), Hook("LocationUpdate") });
            Prefix(Method("Visual.ClockTowerVisual", "ring"),Arg(0),Arg(1),Hook("ClockSignal"));
            Prefix(Method("Visual.JudgeGavelAnimationEffect", "startAnimation"), Instruction.Create(OpCodes.Ldc_I4_1), Hook("Gavel"));
            Prefix(Method("Visual.JudgeGavelAnimationEffect", "stopAnimation"), Instruction.Create(OpCodes.Ldc_I4_0), Hook("Gavel"));
            Prefix(Method("Visual.CasinoChipsManager", "displayChange"), Arg(0), Arg(1), Hook("ChipChange"));

            Postfix(Method(visual, "tryWriteInfo"), () => new[] { Arg(0), Hook("Capture") });
            Prefix(Method(visual, "renew"), Arg(0), Hook("RestorePage"));
            Postfix(Method(visual, "renew"), () => new[] { Arg(0),Arg(2),Hook("ObserveVisual") });
            var reveal = Method(visual, "revealTruth");
            Prefix(reveal, Arg(0), Hook("RestorePage"));
            var truths = reveal.Body.Instructions.Where(i => i.Operand is MethodReference mr && mr.Name == "getTruthString").ToArray();
            if (truths.Length != 2) throw new InvalidOperationException("Truth display changed");
            foreach (var getTruth in truths) InsertAfter(reveal, getTruth, Dup(), Arg(0), Hook("Truth"));
            Postfix(reveal,()=>new[]{Arg(0),Hook("TruthDetails")});
            Postfix(Method(visual,"toggleTruthSymbols"),()=>new[]{Arg(0),Hook("TruthDetails")});
            var toggle=Method(visual,"toggleTruthAndPre");
            var writes=toggle.Body.Instructions.Where(i=>i.Operand is MethodReference mr && mr.Name=="writeDialogue" && mr.Parameters.Count==1).ToArray();
            if(writes.Length!=2) throw new Exception("Truth switch changed");
            foreach(var write in writes)
            {
                var previous = write.Previous;
                InsertAfter(toggle,previous,Dup(),Arg(0),Hook("SwitchedText"));
            }
            Guard("onPress", "Press"); Guard("onButtonRelease", "Click");
            void WhileReading(MethodDefinition m)
            {
                if (m.ReturnType.MetadataType != MetadataType.Void) throw new Exception("Input handler must be void");
                Prefix(m, Hook("JournalOpen"), Instruction.Create(OpCodes.Brfalse, m.Body.Instructions[0]), Instruction.Create(OpCodes.Ret));
            }
            WhileReading(Method("PauseMenu", "onEscape"));
            WhileReading(Method("ControllerSupport.CaseControllerSupportHandler","onEscape"));
            // Searching for a word or address must not switch tools or place a pin.
            foreach (var name in new[]{"toggleString","toggleScissor","togglePen","toggleRubber","placePin","onColourChangeLeft","onColourChangeRight","onScrollWheel"})
                WhileReading(Method("Visual.NoteToolsInputsCallback",name));
            Postfix(Method(visual, "onHover"), () => new[] { Arg(0), Hook("HoverEnter") });
            Postfix(Method(visual, "onUnHover"), () => new[] { Arg(0), Hook("HoverExit") });

            var interaction = Method(handler, "calculateInteraction");
            Prefix(interaction, Arg(1), Box(interaction, 1), Arg(2), Hook("Action"),
                Arg(0), Arg(1), Box(interaction, 1), Arg(2), Hook("BeforeInvestigation"));
            Postfix(interaction, () => new[] { Arg(0), Hook("AfterInvestigation") });
            foreach (var name in new[] { "calculateAbility", "calculateSpecialAbility" })
                Prefix(Method(handler, name), Arg(1), Arg(2), Hook("Ability"));
            Prefix(Method(handler, "calculateLocationAbility"), Arg(1), Arg(2), Hook("LocationAction"));
            var item = Method(handler, "calculateItemAbility");
            Prefix(item, Arg(1), Box(item,1), Arg(2), Hook("ItemAction"));
            var swap = Method(handler, "calculateItemSwap");
            Prefix(swap, Arg(1), Box(swap,1), Arg(2), Box(swap,2), Hook("ItemSwap"));
            var boat = Method(handler, "calculateBoatMovement");
            Prefix(boat, Arg(1), Box(boat,1), Hook("MoveBoat"));
            Prefix(Method(handler, "calculateFinishCase"), Hook("FinishCase"));

            Prefix(Method("CasinoCase", "onCardDrawn", 3), Arg(0), Arg(1), Arg(2), Hook("CardsChanged"));
            // Insert immediately before each concrete draw call, preserving any branch to it
            // and the original evaluation stack. MarkDraw never runs on a failed skill path.
            var draws = new List<string>();
            foreach (var caller in module.GetTypes().Where(t => t.FullName != "CasinoCase").SelectMany(t => t.Methods).Where(m => m.HasBody))
            {
                var sites = caller.Body.Instructions.Where(i => i.Operand is MethodReference mr &&
                    mr.DeclaringType.FullName == "CasinoCase" && (mr.Name == "replaceCard" || mr.Name == "drawNewCards")).ToArray();
                foreach (var site in sites)
                {
                    var type = caller.DeclaringType.FullName;
                    string source = type switch {
                        "Quirks.DrawLeft" or "Quirks.DrawRight" => "调查",
                        "Quirks.SoulRead" => "死亡", "CardShuffler" => "地点",
                        _ when caller.Name == "onSpecialAbility" || type == "Mutt" => "角色",
                        _ => throw new InvalidOperationException("Unknown issuer " + caller.FullName)
                    };
                    var original = Instruction.Create(site.OpCode, (MethodReference)site.Operand);
                    site.OpCode = OpCodes.Nop;
                    site.Operand = null;
                    var code = new List<Instruction> { Arg(0), Instruction.Create(OpCodes.Ldstr, source) };
                    if (source == "调查") { code.Add(Arg(3)); code.Add(Box(caller,3)); }
                    else if (source == "死亡") code.Add(Arg(2));
                    else code.Add(Instruction.Create(OpCodes.Ldnull));
                    code.Add(Hook("MarkDraw"));
                    code.Add(original);
                    code.Add(Hook("ClearDraw"));
                    InsertAfter(caller, site, code.ToArray());
                    draws.Add(type + "." + caller.Name);
                }
            }
            if (draws.Count != 13 || draws.Distinct().Count() != 13) throw new InvalidOperationException("Unexpected draw paths " + string.Join(", ", draws));

            // A callback is a possible issuer, not proof of a change. Preserve the nested
            // call context across broadcasts. Only committed, visible changes go to disk.
            Instruction Str(string value) => Instruction.Create(OpCodes.Ldstr,value);
            string Family(TypeDefinition type)
            {
                for(var t=type.BaseType;t!=null;t=module.GetType(t.FullName)?.BaseType)
                    switch(t.FullName)
                    {
                        case "RoleData": return "角色";
                        case "LocationData": return "地点";
                        case "Quirks.CaseQuirkData": return "规则";
                        case "BackAlleysItem": return "道具";
                    }
                return "";
            }
            var effectMethods=new HashSet<MethodDefinition>();
            void Scope(MethodDefinition m,string kind,params Instruction[] extra)
            {
                if(!effectMethods.Add(m)) throw new Exception("Duplicate scope "+m.FullName);
                Prefix(m,new[]{Arg(0),Str(kind),Hook("EnterEffect")}.Concat(extra).ToArray());
                Postfix(m,()=>new[]{Hook("ExitEffect")});
            }
            foreach(var t in module.Types.Where(t=>Family(t)!="" && !t.IsAbstract))
            foreach(var m in t.Methods.Where(m=>m.HasBody && !m.IsStatic))
            {
                if(m.Name is "changeAbilityTargets" or "changeAbilityData")
                {
                    Postfix(m,()=>new[]{Dup(),Hook("ChangedSelection")});
                    Scope(m,Family(t),Arg(3),Hook("BeginSelection"));
                }
                else if(m.Name is "fetchInvistigationCost" or "fetchArrestCost" or "checkReputationChange" or "onHealthChange" or "changeFuelCost"
                    || (t.Name is "Sailboat" or "IncompetentHelmsman" && m.Name.StartsWith("<") && m.ReturnType.MetadataType==MetadataType.Int32))
                {
                    bool fuel=m.Name=="changeFuelCost" || m.Name.StartsWith("<");
                    string cost=fuel?"油耗":m.Name=="checkReputationChange"?"声望":m.Name=="onHealthChange"?"生命":"费用";
                    Postfix(m,()=>new[]{Dup(),fuel?Instruction.Create(OpCodes.Ldc_I4_0):Instruction.Create(OpCodes.Ldarg,m.Parameters[cost=="费用"?1:m.Parameters.Count-1]),Str(cost),Hook("ModifiedCost")});
                    Scope(m,Family(t));
                }
                else if(m.Name.StartsWith("on",StringComparison.Ordinal) || m.Name is "useAbility" or "useItemAbility" or "caseBegin")
                    Scope(m,Family(t));
            }
            foreach(var name in new[]{"spendChips","gainChips","spendChipsSilent","gainChipsSilent"})
                Scope(Method("CasinoCase",name,name.EndsWith("Silent")?1:3),"结算");
            foreach(var name in new[]{"loseFuel","addFuel"}) Scope(Method("DocksCase",name),"结算");
            Scope(Method("CaseReputationManager","set_reputation"),"结算");
            Scope(Method("ClockCase","waitTime"),"结算");
            foreach(var type in new[]{"ClockCase","CasinoCase","DocksCase","BackAlleysCase"})
            foreach(var m in module.GetType(type).Methods.Where(m=>m.Name is "onInvestigate" or "onArrest"))
                Scope(m,m.Name=="onInvestigate"?"调查":"逮捕");
            Scope(Method("CasinoCase","onCardDrawn",3),"结算");
            Scope(Method("DocksCase","moveBoat",2),"航行");
            Scope(module.GetType("DocksCase").Methods.Single(m=>m.Name=="dredgeRole" && m.Parameters[1].ParameterType.Name.StartsWith("Maybe")),"打捞");
            Scope(module.GetType("Case").Methods.Single(m=>m.Name=="killAddress" && m.Parameters[1].ParameterType.Name.StartsWith("Maybe")),"结算",Arg(1),Hook("KillAttempt"));
            Scope(Method("Case","triggerLocation"),"结算",Arg(1),Hook("TriggeredPlace"));
            var schedule=Method("ClockTower","addNewScheduledRingTime");
            var marker=Method("Case","hasMarkerQuirk");
            Postfix(marker,()=>new[]{Dup(),Arg(1),Box(marker,1),Hook("MarkerUsed")});
            Postfix(schedule,()=>new[]{Arg(0),Arg(1),Hook("ScheduledBell")});
            Scope(Method("ClockTower","doRing"),"结算",Arg(0),Arg(1),Hook("CheckBell"));
            foreach(var (type,name,key) in new[]{("CasinoCase","hideChips","筹码"),("CasinoCase","revealChips","筹码"),
                ("CaseReputationManager","hideReputation","声望"),("CaseReputationManager","unhideReputation","声望"),("DocksCase","setFuelHidden","燃料")})
                Postfix(Method(type,name),()=>new[]{Str(key),Hook("MeterVisibility")});
            var sail=Method("DocksCase","moveBoat",2);
            InsertAfter(sail,sail.Body.Instructions.Single(i=>i.OpCode==OpCodes.Stfld && i.Operand is FieldReference f && f.Name=="position"),Arg(1),Box(sail,1),Hook("Arrived"));
            var mine=Method("NavalMine","explodeMine");
            var blast=mine.Body.Instructions.Single(i=>i.Operand is MethodReference mr && mr.Name=="loseFuel");
            InsertAfter(mine,blast.Previous,Arg(0),Hook("TriggeredPlace"));
            foreach(var m in module.GetType("RoleData").Methods.Where(m=>m.HasBody && m.Name is "resetInfo" or "overrideInfo" or "setDisguise" or "setBoardPosition" or "setTempObscured" or "setTempObscuredImmunity" or "clearTempObscured" or "uninvestigateOuter"))
            {
                if(m.Name.StartsWith("setTemp") && m.Parameters[0].ParameterType.Name!="String") continue;
                string key=m.Name switch{"resetInfo" or "overrideInfo"=>"发言","setDisguise"=>"身份","setBoardPosition"=>"位置","uninvestigateOuter"=>"受阻",_=>"遮蔽"};
                Postfix(m,()=>new[]{Arg(0),Str(key),Hook("RoleTouch")});
            }
            var suspect=Method("Case","checkAddSuspect");
            var addition=suspect.Body.Instructions.Single(i=>i.Operand is MethodReference mr && mr.Name=="Add");
            InsertAfter(suspect,addition,Dup(),Arg(1),Box(suspect,1),Hook("SuspectAdded"));
            Postfix(Method("CardShuffler","forceCloseShuffler"),()=>new[]{Hook("ShufflerClosed")});
            Postfix(Method("Bomb","explode"),()=>new[]{Arg(0),Hook("TriggeredPlace")});
            var dj=Method("DJ","onAbilityUsedAction");
            InsertAfter(dj,dj.Body.Instructions.Single(i=>i.Operand is MethodReference mr && mr.Name=="set_info_string"),Arg(0),Str("发言"),Hook("RoleTouch"));
            var discount=module.GetTypes().Where(t=>t.FullName.StartsWith("Quirks.Sailboat/")).SelectMany(t=>t.Methods)
                .Single(m=>m.ReturnType.MetadataType==MetadataType.Int32 && m.Parameters.Count==2 && m.Parameters[0].ParameterType.Name=="DocksBoat");
            Postfix(discount,()=>new[]{Dup(),Hook("SailDiscount")});
            foreach(var type in new[]{"GoodCop","RatKing"})
            foreach(var m in module.GetType(type).Methods.Where(m=>m.HasBody))
            foreach(var site in m.Body.Instructions.Where(i=>i.Operand is MethodReference mr && mr.Name=="registerRoleChange").ToArray())
                InsertAfter(m,site.Previous,Dup(),Str("身份"),Hook("RoleTouch"));

            // Take the original operands off the evaluation stack exactly once. Neither
            // snapshots nor outer method returns separate a payment from its reactions.
            var watched=new Dictionary<string,string>{
                ["CasinoCase.<chips>k__BackingField"]="筹码",["DocksBoat.fuel"]="燃料",
                ["ClockCase.hours_passed"]="时间进度",["CaseReputationManager._inner_rep"]="声望",
                ["BackAlleysCase.<current_health>k__BackingField"]="生命",["RoleData.ability_exhausted"]="技能",
                ["RoleDataInfo.dead"]="死亡",["RoleDataInfo.hidden"]="隐藏",["RoleDataInfo.arrested"]="逮捕",
                ["RoleDataInfo.obscured"]="遮蔽",["RoleDataInfo.investigated"]="调查"
            };
            var stores=new Dictionary<string,int>();
            foreach(var m in module.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody && !m.IsConstructor))
            foreach(var site in m.Body.Instructions.Where(i=>i.OpCode==OpCodes.Stfld).ToArray())
            {
                var field=(FieldReference)site.Operand;
                if(!watched.TryGetValue(field.DeclaringType.FullName+"."+field.Name,out var key))continue;
                if(field.FieldType.MetadataType is not (MetadataType.Int32 or MetadataType.Boolean))throw new Exception(field.FullName);
                var value=new VariableDefinition(field.FieldType);
                var old=new VariableDefinition(field.FieldType);
                m.Body.Variables.Add(value);m.Body.Variables.Add(old);
                site.OpCode=OpCodes.Stloc;site.Operand=value;
                InsertAfter(m,site,Dup(),Instruction.Create(OpCodes.Ldfld,field),Instruction.Create(OpCodes.Stloc,old),
                    Dup(),Instruction.Create(OpCodes.Ldloc,value),Instruction.Create(OpCodes.Stfld,field),
                    Str(key),Instruction.Create(OpCodes.Ldloc,old),Instruction.Create(OpCodes.Ldloc,value),Hook("Committed"));
                stores[key]=stores.CountFor(key)+1;
            }
            if(stores.Count!=watched.Count)throw new Exception("Missing field hooks "+string.Join(",",watched.Values.Except(stores.Keys)));

            Prefix(Method("Visual.BoardVisualManager", "checkForHover"), Arg(1), Hook("BeginHover"), Arg(2),Hook("HoverMode"));
            Postfix(Method("Visual.BoardVisualManager", "checkForHover"), () => new[] { Hook("EndHover") });
            Postfix(Method(visual, "focus"), () => new[] { Arg(0), Arg(1), Hook("FocusCharacter") });
            Postfix(Method("Visual.LocationVisual", "focus"), () => new[] { Arg(0), Arg(1), Hook("FocusLocation") });
            var lineCtor = Method("RevealLineSettings", ".ctor", 3);
            Postfix(lineCtor, () => new[] { Arg(0), Arg(1), Box(lineCtor,1), Arg(2), Box(lineCtor,2), Arg(3), Box(lineCtor,3), Hook("RegisterLine") });
            Prefix(Method("Visual.RevealLinesManager", "checkRevealLines"), Arg(1), Hook("BeginLines"));
            Postfix(Method("Visual.RevealLinesManager", "checkRevealLines"), () => new[] { Hook("EndLines") });
            Postfix(Method("Visual.RevealLinesManager", "drawLine"), () => new[] { Arg(1), Hook("DrawLine") });

            var wide = typeof(OpCodes).GetFields().Where(f => f.FieldType == typeof(OpCode)).ToDictionary(f => f.Name, f => (OpCode)f.GetValue(null)!);
            var widen = wide.Where(p => p.Value.OperandType == OperandType.ShortInlineBrTarget).ToDictionary(p => p.Value, p => wide[p.Key.Substring(0,p.Key.Length-2)]);
            foreach (var m in modified) foreach (var i in m.Body.Instructions) if (widen.TryGetValue(i.OpCode, out var op)) i.OpCode = op;
            using var stream = new MemoryStream();
            game.Write(stream);
            byte[] result = stream.ToArray();
            using (var check = AssemblyDefinition.ReadAssembly(new MemoryStream(result)))
            {
                var calls = check.MainModule.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody)
                    .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>()
                    .Where(mr => mr.DeclaringType.FullName == history.FullName).GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Count());
                if (calls.Count != expectedCalls.Count || expectedCalls.Any(p => calls.CountFor(p.Key) != p.Value) ||
                    check.MainModule.GetType("Save.CaseSave").Fields.Count(f => f.Name.StartsWith("dupery_history_")) != 2) throw new Exception("Invalid hooks");
            }
            if (modified.Count != 442 || expectedCalls.Values.Sum() != 1308)
                throw new InvalidDataException("补丁调用点与已验证的版本不符。");
            return result;
        }
    }
}
