using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DuperyHistoryMod
{
    // One controller per game scene. Every role shares the same paper, font
    // references and scroll viewport; no canvases are left on destroyed cards.
    public sealed partial class HoverDriver : MonoBehaviour
    {
        private static HoverDriver instance;
        private object host, hover, ability, pause, codex, notes;
        private float entered, nextSave, nextGate, searchDue;
        private bool expanded, allowed;
        private int revision, screenW, screenH, focus = -1, filter;
        private string query = "";
        private RectTransform root, launcher, modal, sheet, hint, viewport, body, thumb, controls;
        private TMP_InputField search;
        private TextMeshProUGUI count;
        private float scroll, maxScroll, thumbHeight, visible, scale, width, height;
        private bool dragging, draggingThumb;
        private float dragY, dragStart;
        private Component cursorController;
        private SpriteRenderer sceneCursor;
        private Image paperCursor;
        private bool suppressingCursor, systemCursorFallback;
        public static bool Opened { get { return instance != null && instance.modal != null; } }
        public static void Attach(object manager)
        {
            if (!(manager is Component c)) return;
            var d = c.GetComponent<HoverDriver>() ?? c.gameObject.AddComponent<HoverDriver>();
            instance = d;
            d.host = manager;
            d.ability = History.Get(manager, "ability_manager");
            d.codex = History.Get(manager, "codex");
            d.pause = History.Get(History.Get(manager, "controller_support_handler"), "pause_menu");
            d.notes = History.Get(manager, "world_manager");
            d.Rebuild();
        }
        private void OnDisable()
        {
            RestoreCursor();
            if (instance == this) { Close(); hover = null; History.Flush(); }
            if (root != null) root.gameObject.SetActive(false);
        }
        private void OnEnable() { if (root != null) root.gameObject.SetActive(true); }
        private void OnDestroy()
        {
            RestoreCursor();
            if (root != null) Destroy(root.gameObject);
            if (instance == this) { instance = null; History.Flush(); }
        }
        private void OnApplicationQuit() { History.Flush(); }

        public static void Enter(object target)
        {
            if (instance == null || Opened) return;
            instance.HideHint();
            instance.hover = target;
            instance.entered = Time.unscaledTime;
        }
        public static void Restart(object target)
        {
            if (instance == null || instance.hover != target) return;
            instance.HideHint();
            instance.entered = Time.unscaledTime;
        }
        public static void Exit(object target)
        {
            if (instance == null || instance.hover != target) return;
            instance.HideHint();
            instance.hover = null;
        }
        private void HideHint()
        {
            if (hint != null) Remove(ref hint);
            if (expanded && hover is Component c && c != null) History.SetCounter(hover, true);
            expanded = false;
        }

        private bool CanOpen()
        {
            if (!History.ReadyToView || Equals(History.Get(ability, "using_ability"), true) ||
                Equals(History.Get(pause, "is_open"), true) || Equals(History.Get(codex, "is_open"), true)) return false;
            foreach (string n in NoteManagers)
                if (Equals(History.Get(History.Get(notes, n), "tool_selected"), true)) return false;
            return true;
        }
        private static readonly string[] NoteManagers = { "pen_manager", "rubber_manager", "pins_controller", "string_manager", "scissor_manager" };
        private bool TextSelected()
        {
            var selected = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
            if (selected == null) return false;
            var field = selected.GetComponent<TMP_InputField>();
            return field != null && field.isFocused;
        }

        private void Update()
        {
            try
            {
                if (host == null || root == null) return;
                float now = Time.unscaledTime;
                if (now >= nextSave) { nextSave = now + 0.7f; History.Flush(); }
                if (screenW != Screen.width || screenH != Screen.height) Rebuild();
                var keys = Keyboard.current;
                if (now >= nextGate)
                {
                    nextGate = now + 0.12f;
                    allowed = CanOpen();
                    if (allowed && !styleChecked)
                    {
                        ResolveStyle();
                        styleChecked = true;
                    }
                    launcher.gameObject.SetActive(allowed && !Opened);
                }
                if (keys != null && keys.hKey.wasPressedThisFrame && !TextSelected())
                {
                    if (Opened) Close();
                    else if (CanOpen()) Open(hover != null && History.CanHover(hover) ? Convert.ToInt32(History.Get(hover, "address")) : -1);
                    return;
                }
                if (Opened)
                {
                    if (keys != null && keys.escapeKey.wasReleasedThisFrame)
                    {
                        if (viewing >= 0) BackToList(); else Close();
                        return;
                    }
                    if (!allowed) { Close(); return; }
                    if (searchDue > 0 && now >= searchDue) Populate(true,true);
                    else if (revision != History.Revision) Populate(false);
                    if (keys != null && !TextSelected())
                    {
                        if (viewing >= 0)
                        {
                            if (keys.leftArrowKey.wasPressedThisFrame && viewing > 0) InspectStep(viewing - 1);
                            else if (keys.rightArrowKey.wasPressedThisFrame && viewing < History.LastStep) InspectStep(viewing + 1);
                        }
                        else if (keys.ctrlKey.isPressed && keys.fKey.wasPressedThisFrame)
                        {
                            search.Select(); search.ActivateInputField();
                        }
                        if (keys.pageDownKey.wasPressedThisFrame) ScrollTo(scroll + visible * 0.9f);
                        if (keys.pageUpKey.wasPressedThisFrame) ScrollTo(scroll - visible * 0.9f);
                        if (keys.homeKey.wasPressedThisFrame) ScrollTo(0);
                        if (keys.endKey.wasPressedThisFrame) ScrollTo(maxScroll);
                    }
                    ScrollInput();
                    return;
                }
                if (hover == null) return;
                if (!(hover is Component comp) || comp == null || !comp.gameObject.activeInHierarchy || !History.CanHover(hover))
                {
                    HideHint(); hover = null; return;
                }
                if (!allowed) { HideHint(); entered = now; return; }
                if (now - entered >= 1f && (!expanded || revision != History.Revision)) ShowHint();
                if (expanded) ScrollInput();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DuperyHistory UI] " + e);
                Close(); HideHint(); hover = null;
            }
        }
        private void RestoreCursor()
        {
            if (paperCursor != null) paperCursor.enabled = false;
            if (suppressingCursor && sceneCursor != null) sceneCursor.forceRenderingOff = false;
            if (systemCursorFallback) Cursor.visible = false;
            suppressingCursor = systemCursorFallback = false;
        }

        // The game's cursor lives in the world, behind every overlay canvas.
        // Draw the same sprite above our paper after CursorController.Update.
        // Keep its original hotspot and let all raycasts pass through it.
        private void LateUpdate()
        {
            var pointer = Pointer.current;
            if (root == null || pointer == null || instance != this)
            {
                RestoreCursor();
                return;
            }
            Vector2 pt = pointer.position.ReadValue();
            if (modal == null &&
                !(launcher != null && launcher.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(launcher,pt)) &&
                !(hint != null && RectTransformUtility.RectangleContainsScreenPoint(hint,pt)))
            {
                RestoreCursor();
                return;
            }
            var camera = Camera.main;
            if (sceneCursor == null || cursorController == null || sceneCursor.sprite == null || camera == null)
            {
                if (!systemCursorFallback && !Cursor.visible)
                {
                    RestoreCursor();
                    Cursor.visible = systemCursorFallback = true;
                }
                return;
            }
            if (systemCursorFallback) RestoreCursor();
            if (Cursor.visible || !sceneCursor.enabled || !sceneCursor.gameObject.activeInHierarchy || sceneCursor.color.a <= 0 ||
                (sceneCursor.forceRenderingOff && !suppressingCursor))
            {
                RestoreCursor();
                return;
            }
            if (paperCursor == null)
            {
                var rect = Rect("案卷指针",root);
                rect.anchorMin = rect.anchorMax = Vector2.zero;
                paperCursor = Fill(rect,Color.white,false);
            }
            var box = paperCursor.rectTransform;
            if (box.GetSiblingIndex() != root.childCount-1) box.SetAsLastSibling();
            var sprite = sceneCursor.sprite;
            paperCursor.sprite = sprite;
            paperCursor.color = sceneCursor.color;
            var pixels = sprite.rect.size;
            box.pivot = new Vector2(sprite.pivot.x/pixels.x,sprite.pivot.y/pixels.y);
            var origin = sceneCursor.transform.position;
            Vector2 screen = camera.WorldToScreenPoint(origin);
            Vector2 offset = screen - (Vector2)camera.WorldToScreenPoint(cursorController.transform.position);
            Vector2 corner = camera.WorldToScreenPoint(sceneCursor.transform.TransformPoint(pixels / sprite.pixelsPerUnit));
            box.sizeDelta = (corner-screen)/scale;
            box.anchoredPosition = (pt+offset)/scale;
            paperCursor.enabled = true;
            sceneCursor.forceRenderingOff = suppressingCursor = true;
        }

        private void ScrollTo(float value)
        {
            scroll = Mathf.Clamp(value, 0, maxScroll);
            if (body != null) body.anchoredPosition = new Vector2(0, scroll);
            if (thumb != null) thumb.anchoredPosition = new Vector2(thumb.anchoredPosition.x, -(visible - thumbHeight) * scroll / Mathf.Max(maxScroll, 1));
        }
        private void ScrollInput()
        {
            var mouse = Mouse.current;
            if (mouse == null || maxScroll <= 0 || viewport == null) return;
            float y = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(y) > 0.01f) ScrollTo(scroll - Mathf.Clamp(Mathf.Abs(y) < 10f ? y * 42 : y * 0.52f, -320, 320));
            if (!Opened) return;
            Vector2 pt = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame)
            {
                dragging = RectTransformUtility.RectangleContainsScreenPoint(viewport, pt);
                if (dragging)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, pt, null, out var local);
                    draggingThumb = local.x >= viewport.rect.width - 24;
                    if (draggingThumb) ScrollTo((-local.y - thumbHeight/2) / Mathf.Max(1,visible-thumbHeight) * maxScroll);
                    dragY = pt.y; dragStart = scroll;
                }
            }
            if (!mouse.leftButton.isPressed) dragging = false;
            if (dragging)
                ScrollTo(dragStart + (pt.y - dragY) / scale * (draggingThumb ? -maxScroll / Mathf.Max(1,visible-thumbHeight) : 1));
        }
        private void Rebuild()
        {
            bool reopen = Opened;
            Close(); HideHint(); Remove(ref root);
            screenW = Screen.width; screenH = Screen.height;
            scale = Mathf.Max(0.25f, Mathf.Min(screenW/1600f, screenH/900f));
            width = screenW / scale; height = screenH / scale;
            root = Rect("Dupery 笔记", null);
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31100;
            canvas.scaleFactor = scale;
            root.gameObject.AddComponent<GraphicRaycaster>();
            cursorController = History.Get(Type.GetType("CursorController, Assembly-CSharp"),"instance") as Component;
            sceneCursor = History.Get(cursorController,"cursor_sr") as SpriteRenderer;
            styleChecked = false;
            ResolveStyle();
            launcher = Rect("案件记录 H", root);
            Place(launcher, (width - 134)/2, 4, 134, 37);
            var image = Fill(launcher, Color.white, true, smallPaper);
            MakeButton(image, () => Open(-1));
            launchText = Label(launcher, "案卷  <size=83%>[H]</size>", 20, Ink, 0, 0, 134, 36, true);
            allowed = CanOpen();
            launcher.gameObject.SetActive(allowed);
            if (reopen) Open(focus, true);
        }
        private void Open(int address, bool keep = false)
        {
            if (Opened || !CanOpen()) return;
            allowed = true;
            HideHint(); hover = null; dragging = false;
            focus = address;
            if (!keep) { filter = 0; query = ""; scroll = 0; viewing = -1; }
            launcher.gameObject.SetActive(false);
            modal = Rect("案卷遮罩", root); Place(modal,0,0,width,height);
            MakeButton(Fill(modal, new Color(0.01f,0.01f,0.02f,0.65f),true), Close, false);
            sheet = Paper(modal, "案卷", 0, 0, PanelW, PanelH, true);
            Place(sheet, (width-PanelW)/2, (height-PanelH)/2, PanelW, PanelH);
            BuildHeader();
            Populate(true);
        }
        private void Close()
        {
            RestoreCursor();
            if (modal == null) return;
            if (search != null && search.isFocused) search.DeactivateInputField();
            searchDue = 0;
            Remove(ref modal);
            sheet = viewport = body = controls = thumb = null; search = null; count = null;
            dragging = false;
            if (launcher != null) launcher.gameObject.SetActive(allowed);
        }

        private void ShowHint()
        {
            HideHint();
            if (reference == null || !styleChecked) ResolveStyle();
            int address = Convert.ToInt32(History.Get(hover, "address"));
            var groups = History.Journal(address);
            if (groups.Count == 0) { revision = History.Revision; expanded = true; return; }
            History.SetCounter(hover, false);
            const float w = 504, padding = 24, top = 74, bottom = 20;
            hint = Paper(root, "角色记录", 0,0,w,300,false);
            Label(hint, History.Person(address), 25, Ink, padding, 21, w-170, 40, false,true);
            Label(hint, "H  查阅", 18, Muted, w-115, 22, 95, 40, true);
            Rule(hint, padding, 65, w-2*padding, 1.6f);
            float content = BuildList(hint, groups, w-2*padding, true);
            float h = Mathf.Min(Mathf.Max(top+content+bottom, 136), Mathf.Min(680, height-48));
            FinishList(padding,top,w-2*padding,h-top-bottom,content,0);
            Vector2 pt = Mouse.current == null ? new Vector2(width/2,height/2) : Mouse.current.position.ReadValue()/scale;
            float x = pt.x + 22;
            if (x+w > width-12) x = pt.x-w-22;
            float y = Mathf.Clamp(height-pt.y-12, 14, height-h-14);
            Place(hint, Mathf.Clamp(x,14,width-w-14),y,w,h);
            revision = History.Revision; expanded = true;
        }
    }
}
