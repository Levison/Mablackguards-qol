// Compile-only stand-in for the UnityEngine members used by the battle-speed plugin.
// The shipped plugin still binds to the game's UnityEngine.dll at runtime.
namespace UnityEngine
{
    public class Object {}
    public class Component : Object {}
    public class Behaviour : Component {}
    public class MonoBehaviour : Behaviour {}

    public struct Rect
    {
        public Rect(float x, float y, float width, float height) {}
    }

    public class GUI
    {
        public static void Label(Rect position, string text) {}
    }

    public class Time
    {
        public static float timeScale { get { return 0f; } set {} }
    }

    public enum KeyCode
    {
        F8 = 289
    }

    public class Input
    {
        public static bool GetKeyDown(KeyCode key) { return false; }
    }
}
