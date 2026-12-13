using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using UnityEngine.InputSystem;

namespace DuperyHistoryMod
{
    public static partial class History
    {
        private sealed class PageState
        {
            public int cursor = -1, revision;
            public List<string> lines;
            public string original;
        }
        private static ConditionalWeakTable<object, PageState> pages = new ConditionalWeakTable<object, PageState>();

        private static bool ShiftDown() { return Keyboard.current != null && Keyboard.current.shiftKey.isPressed; }
        public static bool CanHover(object visual)
        {
            return Data != null && !Flag(visual, "hidden") && !Flag(visual, "truth_time") &&
                !Flag(Get(visual, "override_click"), "is_some");
        }
        public static bool CanInspect(object visual)
        {
            return CanHover(visual) && (Flag(visual, "investigated") || Flag(visual, "dead"));
        }
        public static bool HasHistory(object visual)
        {
            if (!CanHover(visual)) return false;
            // Doors can already have been mentioned in statements or selected
            // as targets. Browsing these entries must never consume the click.
            return Flag(visual,"investigated") || Flag(visual,"dead") ||
                Journal(Convert.ToInt32(Get(visual,"address"))).Count > 0;
        }
        private static bool CanPage(object visual)
        {
            return CanInspect(visual) && (Flag(visual, "dead") || !Flag(visual, "ability_available")) &&
                !Flag(visual, "button_pressed") && !Flag(visual, "attempting_investigation") && !Flag(visual, "attempting_ability");
        }
        public static bool Press(object visual, object pointer)
        {
            try
            {
                if (HoverDriver.Opened) return true;
                if (Convert.ToString(Get(pointer, "button")) != "Left" || ShiftDown()) return false;
                return CanPage(visual);
            }
            catch (Exception e) { Warn(e); return false; }
        }

        private static void WritePage(object box, string value, bool restore)
        {
            var type = box.GetType();
            if (restore && type.GetMethod("setDialogue", new[] { typeof(string) }) is System.Reflection.MethodInfo setter)
            {
                Call(box, "forceEnd");
                setter.Invoke(box, new object[] { value });
                Call(box, "forceEnd");
            }
            else
            {
                type.GetMethod("writeDialogue", new[] { typeof(string) }).Invoke(box, new object[] { value });
                if (Flag(box, "is_open")) Call(box, "forceEnd");
            }
        }

        public static bool Click(object visual, bool left)
        {
            try
            {
                if (HoverDriver.Opened) return true;
                if (!left || ShiftDown() || !CanPage(visual)) return false;
                PageState page = pages.GetOrCreateValue(visual);
                if (page.lines == null || page.revision != Revision)
                {
                    page.lines = PageLines(visual);
                    page.revision = Revision;
                    page.cursor = -1;
                }
                if (page.lines.Count == 0) return false;
                object box = Get(visual, "text_box");
                if (page.original == null)
                    page.original = (Get(visual, "current_dialogue") as string) ?? (Call(box, "getWrittenText") as string) ?? "";
                page.cursor = (page.cursor + 1) % page.lines.Count;
                WritePage(box, page.lines[page.cursor], false);
                SetCounter(visual, true);
                HoverDriver.Restart(visual);
                return true;
            }
            catch (Exception e) { Warn(e); return false; }
        }

        // CharacterVisual uses the current text box as the pre-truth message.
        // Put the game's own rich text back before it reads or renews the box.
        public static void RestorePage(object visual)
        {
            try
            {
                if (!pages.TryGetValue(visual, out var page) || page.original == null) return;
                SetCounter(visual, false);
                WritePage(Get(visual, "text_box"), page.original, true);
                pages.Remove(visual);
            }
            catch (Exception e) { Warn(e); }
        }

        private static string CleanTitle(string title)
        { return Regex.Replace(title ?? "", @"  <size=\d+%>历史 \d+/\d+</size>$", ""); }
        public static void SetCounter(object visual, bool show)
        {
            try
            {
                object label = Get(visual, "character_name");
                if (label == null) return;
                string current = Convert.ToString(Get(label, "text"));
                string title = CleanTitle(current);
                if (show && pages.TryGetValue(visual, out var page) && page.cursor >= 0 && page.lines != null)
                    title += "  <size=50%>历史 " + (page.cursor + 1) + "/" + page.lines.Count + "</size>";
                if (title == current) return;
                var property = label.GetType().GetProperty("text", Flags);
                if (property != null) property.SetValue(label, title, null);
                else label.GetType().GetField("text", Flags).SetValue(label, title);
            }
            catch (Exception e) { Warn(e); }
        }
        public static void HoverEnter(object visual)
        { try { if (HasHistory(visual)) HoverDriver.Enter(visual); } catch (Exception e) { Warn(e); } }
        public static void HoverExit(object visual)
        { try { HoverDriver.Exit(visual); SetCounter(visual, true); } catch (Exception e) { Warn(e); } }
    }
}
