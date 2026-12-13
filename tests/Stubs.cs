using System.Text.Json;

// The production archive codec, query and action code are compiled unchanged.
// Stubs only supply game/Unity presentation objects.
public class Visual
{
    public int address = 8;
    public bool dead, truth_time, hidden, arrested, obscured, ability_available, button_pressed, attempting_investigation, attempting_ability;
    public bool investigated = true;
    public string current_dialogue = "第一句";
    public Role role_data = new Role(), visual_data = new Role();
    public Text character_name = new Text { text = "初始身份" };
    public Maybe override_click = new Maybe();
    public Box text_box = new Box();
}
public class Box
{
    public string text;
    public void writeDialogue(string value) { text = value; }
    public void setDialogue(string value) { text = value; }
    public void forceEnd() {}
    public string getWrittenText() { return text; }
}
public class Text { public string text; }
public class Role
{
    public int address = 8;
    public bool Investigated = true;
    public string role = "OTHER", name = "初始身份", description = "公开身份说明", position = "(2,3)";
    public bool Dead, Hidden, Obscured;
    public bool getIsDead() { return Dead; }
    public bool getIsInvestigated() { return Investigated; }
    public bool getIsHidden() { return Hidden; }
    public bool getIsObscured() { return Obscured; }
    public Role getVisualRole() { return this; }
    public int getAddress() { return address; }
    public string getBoardPosition() { return position; }
}
public class Maybe { public bool is_some {get;set;} public object value; }
public class Info { public int value; public string suit; }
public class Card { public Info info; public bool face_up, smudged; }
public class CardTarget { public Card card_picked; public string as_debug { get { throw new Exception("never read private debug data"); } } }
public class Save { public string dupery_history_id; public int dupery_history_cursor; }
public class Handler { public Snap last_snap = new Snap(); }
public class Snap { public object payload = new ClockPayload(); public int? shown; public int? visual_hours_passed => shown ?? (payload as ClockPayload)?.hour_passed; public Dictionary<int, Role> address_occupents = new Dictionary<int, Role>(); }
public class ClockPayload { public int hour_passed; }
public class Payload { public Card left_card, right_card; public int chips; public bool chips_hidden; }
public class Place { public Role visual_location = new Role { name = "Card Shuffler" }; public string name = "SECRET"; }
public class Point { public int x,y; public override string ToString()=> "(" + x + ", " + y + ")"; }
namespace DuperyHistoryMod
{
    public static class HoverDriver
    {
        public static bool Opened;
        public static void Attach(object manager) {}
        public static void Restart(object v) {}
        public static void Enter(object v) {}
        public static void Exit(object v) {}
    }
}
namespace UnityEngine
{
    public static class Application { public static string persistentDataPath = Path.Combine(AppContext.BaseDirectory, "test-data-v3",Environment.GetEnvironmentVariable("DUPERY_TEST_RUN") ?? "default"); }
    public static class Debug { public static void LogWarning(object v) { Console.WriteLine("Warning: " + v); } }
    public static class JsonUtility
    {
        public static string ToJson(object value)
        {
            if (value is DuperyHistoryMod.Archive) throw new Exception("Unity does not serialize the archive");
            return JsonSerializer.Serialize(value, new JsonSerializerOptions { IncludeFields=true });
        }
    }
}
namespace UnityEngine.InputSystem
{
    public class Key { public bool isPressed; }
    public class Keyboard { public static Keyboard current; public Key shiftKey = new Key(); }
}
