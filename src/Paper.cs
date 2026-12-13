using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DuperyHistoryMod
{
    public sealed partial class HoverDriver
    {
        private static readonly Color Ink = new Color32(27, 25, 25, 255);
        private static readonly Color Muted = new Color32(85, 82, 80, 255);
        private static readonly Color Red = new Color32(158, 30, 30, 255);
        private static readonly Color Blue = new Color32(21, 94, 131, 255);
        private static readonly Color Line = new Color32(49, 45, 43, 95);
        private const float PanelW = 986, PanelH = 798, Margin = 39;
        private TMP_Text reference;
        private Sprite paperSprite, smallPaper;
        private bool haveSuits, styleChecked;
        private TextMeshProUGUI launchText;
        private TMP_SpriteAsset suitAsset;
        private int viewing = -1;
        private float listOffset;
        private static readonly Regex CardPattern = new Regex("(红桃|方块|梅花|黑桃)(10|[2-9AJQK])");
        private void ResolveStyle()
        {
            var texts = FindObjectsOfType<TMP_Text>();
            foreach (var t in texts)
            {
                if (t == null || t.canvas == null || t.transform.IsChildOf(root)) continue;
                string label = Regex.Replace(t.text ?? "", @"<[^>]+>|\s", "");
                if (label == "犯罪现场" || label.Equals("CRIMESCENE", StringComparison.OrdinalIgnoreCase))
                { reference = t; break; }
                if (reference == null || t.font != null && t.font.name.IndexOf("typewriter", StringComparison.OrdinalIgnoreCase) >= 0)
                    reference = t;
            }
            foreach (var image in FindObjectsOfType<Image>())
            {
                if (image.sprite == null || image.transform.IsChildOf(root)) continue;
                if (image.sprite.name == "GameScene_LocationCards_Base") paperSprite = image.sprite;
                if (image.sprite.name == "SimpleDialogueBoxWhite") smallPaper = image.sprite;
            }
            if (launchText != null && reference != null)
            {
                launchText.font = reference.font;
                launchText.fontSharedMaterial = reference.font.material;
            }
            if (!haveSuits)
            {
                foreach (var atlas in Resources.FindObjectsOfTypeAll<TMP_SpriteAsset>())
                {
                    if (atlas == null || atlas.GetSpriteIndexFromName("s_heart") < 0 || atlas.GetSpriteIndexFromName("s_spade") < 0 ||
                        atlas.GetSpriteIndexFromName("s_diamond") < 0 || atlas.GetSpriteIndexFromName("s_club") < 0) continue;
                    suitAsset = atlas;
                    haveSuits = true;
                    break;
                }
            }
        }
        private static void Remove(ref RectTransform element)
        {
            if (element != null)
            {
                element.gameObject.SetActive(false);
                Destroy(element.gameObject);
            }
            element = null;
        }
        private static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform;
            if (parent != null) r.SetParent(parent, false);
            return r;
        }
        private static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
            rect.anchoredPosition = new Vector2(x,-y);
            rect.sizeDelta = new Vector2(w,h);
        }
        private static Image Fill(RectTransform box, Color color, bool ray = false, Sprite sprite = null)
        {
            var image = box.gameObject.AddComponent<Image>();
            image.color = color; image.raycastTarget = ray;
            if (sprite != null)
            {
                image.sprite = sprite;
                if (sprite.border != Vector4.zero)
                {
                    image.type = Image.Type.Sliced;
                    image.pixelsPerUnitMultiplier = 2.6f;
                }
            }
            return image;
        }
        private RectTransform Paper(Transform parent, string name, float x, float y, float w, float h, bool ray)
        {
            var p = Rect(name, parent);
            Place(p,x,y,w,h);
            Fill(p, new Color32(252,251,248,255), ray, paperSprite);
            var shadow = p.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0,0,0,0.66f); shadow.effectDistance = new Vector2(5,-6);
            // Intercept the sheet itself so a blank patch doesn't close the modal.
            if (ray) MakeButton(p.GetComponent<Image>(), () => {}, false);
            return p;
        }
        private static RectTransform Rule(Transform parent, float x, float y, float w, float h, Color? color = null)
        {
            var box = Rect("分隔线", parent); Place(box,x,y,w,h); Fill(box,color ?? Line); return box;
        }
        private TextMeshProUGUI Label(Transform parent, string text, float size, Color color, float x, float y, float w, float h, bool centered = false, bool bold = false)
        {
            var r = Rect("文字", parent); Place(r,x,y,w,h);
            var tmp = r.gameObject.AddComponent<TextMeshProUGUI>();
            if (reference != null)
            {
                tmp.font = reference.font;
                tmp.fontSharedMaterial = reference.font.material;
                tmp.spriteAsset = haveSuits ? suitAsset : reference.spriteAsset;
            }
            tmp.color = color; tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            tmp.fontSize = size; tmp.enableAutoSizing = false; tmp.enableWordWrapping = true; tmp.raycastTarget = false;
            tmp.margin = Vector4.zero; tmp.richText = true;
            tmp.alignment = centered ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.text = text;
            return tmp;
        }
        private static void MakeButton(Image image, Action callback, bool highlight = true)
        {
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (highlight)
            {
                var colors = ColorBlock.defaultColorBlock;
                colors.highlightedColor = new Color(0.83f,0.82f,0.77f);
                colors.selectedColor = Color.white;
                colors.pressedColor = new Color(0.66f,0.65f,0.61f);
                colors.fadeDuration = 0.07f; button.colors = colors;
            }
            else button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => callback());
        }
        private void ButtonAt(Transform parent, string text, float x, float y, float w, float h, float size, bool selected, Action callback)
        {
            var b = Rect("筛选 " + text, parent); Place(b,x,y,w,h);
            var image = Fill(b, selected ? Ink : new Color(0.91f,0.905f,0.89f,0.95f), true);
            MakeButton(image, callback);
            Label(b,text,size,selected ? Color.white : Ink,0,0,w,h,true,selected);
        }
        private void BuildHeader()
        {
            if (reference == null || !styleChecked) ResolveStyle();
            Label(sheet,"案件记录",33,Ink,Margin,19,224,55,false,true);
            count = Label(sheet,"",18,Muted,217,23,296,47);
            SearchField();
            ButtonAt(sheet,"关闭",PanelW-Margin-82,29,82,37,19,false,Close);
            Rule(sheet, Margin,82,PanelW-Margin*2,2,Ink);
        }
        private void SearchField()
        {
            var box = Rect("查找",sheet);
            Place(box,PanelW-Margin-419,28,318,39);
            var paper = Fill(box,new Color32(231,229,223,255),true);
            var clip = Rect("输入区域",box);
            Place(clip,12,0,238,39); clip.gameObject.AddComponent<RectMask2D>();
            var placeholder = Label(clip,"查找名字、发言或牌面",18,Muted,0,0,238,39);
            var input = Label(clip,"",19,Ink,0,0,238,39);
            input.enableWordWrapping = false; input.richText = false;
            var f = box.gameObject.AddComponent<TMP_InputField>();
            f.textViewport = clip; f.textComponent = input; f.placeholder = placeholder;
            f.targetGraphic = paper; f.lineType = TMP_InputField.LineType.SingleLine;
            f.navigation = new Navigation { mode = Navigation.Mode.None };
            f.richText = false; f.characterLimit = 48;
            f.text = query;
            f.onValueChanged.AddListener(s => {
                query=s;
                if (Opened && viewing < 0) searchDue=Time.unscaledTime+0.08f;
            });
            search = f;
            ButtonAt(box,"清空",255,2,60,35,16,false,() => { if (search != null) search.text = ""; });
        }
        private float FilterBar()
        {
            Remove(ref controls);
            controls = Rect("分类及编号",sheet);
            float avail = PanelW-2*Margin;
            Place(controls,Margin,97,avail,96);
            bool casino = History.HasCards;
            if (!casino && History.Filters[filter] == "手牌") filter = 0;
            int countFilters = History.Filters.Length - (casino ? 0 : 1), column = 0;
            float stride = (avail+7)/countFilters;
            for (int i=0; i<History.Filters.Length; ++i)
            {
                if (!casino && History.Filters[i] == "手牌") continue;
                int chosen = i;
                ButtonAt(controls,History.Filters[i],column++*stride,0,stride-7,40,21,i==filter,() => { filter=chosen; Populate(true); });
            }
            int[] people = History.Addresses();
            float cell = Mathf.Min(49,(avail-133)/Mathf.Min(18,Mathf.Max(1,people.Length)));
            int perRow = Mathf.Max(1, Mathf.FloorToInt((avail-132)/cell));
            Label(controls,"角色",18,Muted,0,52,56,34);
            ButtonAt(controls,"不限",56,52,62,34,18,focus < 1,() => { focus=-1; Populate(true); });
            for (int i=0; i<people.Length; ++i)
            {
                int n = people[i];
                ButtonAt(controls,n.ToString(),132+(i%perRow)*cell,52+(i/perRow)*39,cell-4,34,20,focus==n,() =>
                    { focus = focus == n ? -1 : n; Populate(true); });
            }
            return 198 + 39 * (Math.Max(0,people.Length-1)/perRow);
        }
        private void BackToList()
        {
            viewing = -1;
            scroll = listOffset;
            Populate(false);
        }
        private void InspectStep(int number)
        {
            if (viewing < 0) listOffset = scroll;
            viewing = number;
            Populate(true);
        }
        private float StepBar()
        {
            Remove(ref controls);
            controls = Rect("回看",sheet);
            Place(controls,Margin,98,PanelW-2*Margin,46);
            ButtonAt(controls,"返回记录",0,0,137,40,19,true,BackToList);
            Label(controls,viewing==0?"起始局面":"第 " + viewing + " 步后的局面",22,Ink,164,0,338,40);
            if (viewing > 0) ButtonAt(controls,"上一步",660,0,117,40,19,false,() => InspectStep(viewing-1));
            if (viewing < History.LastStep) ButtonAt(controls,"下一步",791,0,117,40,19,false,() => InspectStep(viewing+1));
            return 158;
        }
        private float listTop;
        private RectTransform footer;
        private void Populate(bool resetScroll, bool keepControls = false)
        {
            if (sheet == null) return;
            searchDue = 0;
            bool detail = viewing >= 0;
            search.gameObject.SetActive(!detail);
            if (detail) listTop = StepBar();
            else if (controls == null || (resetScroll && !keepControls) || controls.name == "回看") listTop = FilterBar();
            Remove(ref viewport);
            Remove(ref footer);
            footer = Rect("提示", sheet); Place(footer, Margin,PanelH-57,PanelW-2*Margin,46);
            string note = History.Error.Length > 0 ? "记录异常，详见游戏日志" : History.Notice;
            string label = focus > 0 ? History.Person(focus) : "全案";
            var groups = detail ? new List<Section>{History.AtStep(viewing)} : History.Journal(focus,History.Filters[filter],query);
            count.text = detail ? "回看" : label + "  ·  " + groups.Count + " 组";
            var h = BuildList(sheet,groups,PanelW-2*Margin,false);
            FinishList(Margin,listTop,PanelW-2*Margin,PanelH-listTop-67,h,resetScroll ? 0 : scroll);
            Rule(footer,0,0,PanelW-2*Margin,1);
            Label(footer, note.Length > 0 ? note : detail ? "只显示当时已知的信息    ·    ← → 切换步骤" : History.Filters[filter]=="连锁" ? "每步从 1 开始    ·    2→3 表示第 2 项触发第 3 项" : "最新在前    ·    同一步按发生顺序",16,note.Length > 0 ? Red : Muted,0,3,454,38);
            if (maxScroll > 0)
            {
                ButtonAt(footer,detail?"顶部":"最新",472,7,76,30,16,false,() => ScrollTo(0));
                ButtonAt(footer,detail?"底部":"最早",556,7,76,30,16,false,() => ScrollTo(maxScroll));
            }
            if (!detail) ButtonAt(footer,"重置筛选",PanelW-2*Margin-118,7,118,30,16,false,() => {
                focus = -1; filter = 0; query = ""; search.SetTextWithoutNotify(""); Populate(true);
            });
            revision = History.Revision;
        }

        private string MarkCards(string text)
        {
            // The board's four classification colours, darkened for print.
            text = text.Replace("老实人","<color=#176593>老实人</color>").Replace("搅局者","<color=#905808>搅局者</color>")
                .Replace("爪牙","<color=#AA2121>爪牙</color>").Replace("叛徒","<color=#7D22B7>叛徒</color>");
            return CardPattern.Replace(text, m =>
            {
                string colour, sprite;
                switch (m.Groups[1].Value)
                {
                    case "红桃": colour="B31F22"; sprite="s_heart"; break;
                    case "梅花": colour="176D9C"; sprite="s_club"; break;
                    case "方块": colour="935B0C"; sprite="s_diamond"; break;
                    default: colour="7620B3"; sprite="s_spade"; break;
                }
                string rank = m.Groups[2].Value;
                string icon = haveSuits ? "<sprite name=\"" + sprite + "\" color=#" + colour + ">" : "";
                return "<nobr>" + icon + "<color=#" + colour + ">" + (haveSuits?"":m.Groups[1].Value) + "<b><size=110%>" + rank + "</size></b></color></nobr>";
            });
        }
        private float WriteLine(Transform parent, string data, float x, float y, float w, float size, Color colour, bool bold = false)
        {
            string clean = data.Replace("<", "〈").Replace(">", "〉");
            var t = Label(parent, MarkCards(clean),size,colour,x,y,w,32,false,bold);
            t.alignment = TextAlignmentOptions.TopLeft;
            float h = Mathf.Ceil(t.GetPreferredValues(t.text,w,Mathf.Infinity).y)+1;
            Place(t.rectTransform,x,y,w,h);
            return h;
        }
        private float BuildList(Transform parent, List<Section> groups, float w, bool compact)
        {
            viewport = Rect("内容区域",parent);
            viewport.gameObject.AddComponent<RectMask2D>();
            body = Rect("记录",viewport);
            float indent = compact ? 62 : 98;
            float font = compact ? 20 : 21.5f;
            float y = 3;
            if (groups.Count == 0)
            {
                Label(body,"没有匹配记录",24,Muted,0,60,w,54,true);
                return 140;
            }
            bool first = true;
            foreach (var group in groups)
            {
                if (!first) { y += compact ? 5 : 6; Rule(body,0,y,w-20,1); y += compact ? 9 : 12; }
                first = false;
                string index = group.step == 0 ? "起" : group.step.ToString("00");
                Label(body,index,compact ? 21 : 23,Red,0,y,indent-12,30,true,true);
                bool drill = !compact && viewing < 0;
                if (drill) ButtonAt(body,"回看",w-105,y,75,29,16,false,() => InspectStep(group.step));
                string title = group.title;
                if (compact && hover != null)
                {
                    string self = History.Person(Convert.ToInt32(History.Get(hover,"address"))) + " · ";
                    if (title.StartsWith(self,StringComparison.Ordinal)) title = title.Substring(self.Length);
                }
                y += Mathf.Max(28,WriteLine(body,title,indent,y,w-indent-(drill?123:21),compact ? 21.5f : 23.5f,Ink,true)) + (compact?4:7);
                int firstDraw = group.rows.FindIndex(row => row.record.kind=="换牌");
                bool chain = firstDraw >= 0 && group.rows.FindIndex(firstDraw+1, row => row.record.kind=="换牌") >= 0;
                foreach (var row in group.rows)
                {
                    string text = row.body;
                    Color tagColour = row.tag == "换牌" ? Blue : row.tag == "状态" || row.tag == "真相" ? Red : Muted;
                    if(row.record.kind=="连锁")tagColour=row.tag.Contains("→")?Blue:Red;
                    if (row.record.kind == "换牌")
                    {
                        string transfers = row.record.text.Replace("\n", compact && !haveSuits ? "\n" : "     ");
                        string issuer = string.IsNullOrEmpty(row.record.source) ? "来源未明" : row.record.source;
                        bool named = group.title.StartsWith(issuer + " · ",StringComparison.Ordinal) || group.title == "使用" + issuer;
                        if (compact && named && issuer.StartsWith("#") && issuer.IndexOf(' ') > 0)
                            issuer = issuer.Substring(issuer.IndexOf(' ')+1);
                        text = named && !chain ? transfers : issuer + (compact && !haveSuits ? "\n" : "    ") + transfers;
                    }
                    float tagSize = compact ? (row.tag.Length >= 3 ? 15 : 17) : 18;
                    var tag=Label(body,row.tag,tagSize,tagColour,0,y+1,indent-12,26,true);
                    tag.enableAutoSizing = true; tag.fontSizeMax = tagSize; tag.fontSizeMin = 13;
                    y += Mathf.Max(25,WriteLine(body,text,indent,y,w-indent-22,font,Ink)) + (compact ? 5 : 6);
                }
            }
            return y+3;
        }
        private void FinishList(float x, float y, float w, float view, float content, float initial)
        {
            visible = view;
            Place(viewport,x,y,w,view);
            Place(body,0,0,w,content);
            maxScroll = Mathf.Max(0,content-view);
            thumb = null;
            if (maxScroll > 0)
            {
                Rule(viewport,w-9,0,2,view,new Color32(202,198,188,255));
                thumbHeight = Mathf.Min(view,Mathf.Max(32,view*view/content));
                thumb = Rule(viewport,w-11,0,6,thumbHeight,Muted);
            }
            ScrollTo(initial);
        }
    }
}
