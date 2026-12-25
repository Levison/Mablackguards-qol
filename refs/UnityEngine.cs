// Compile-only stand-in for the UnityEngine members used by the QoL plugins.
// The shipped plugins still bind to the game's UnityEngine.dll at runtime.
namespace UnityEngine
{
    public class Object
    {
        public string name { get { return null; } set {} }
        public int GetInstanceID() { return 0; }
        public static Object[] FindObjectsOfType(System.Type type) { return null; }
        public static Object Instantiate(Object original) { return null; }
    }

    public class Component : Object
    {
        public GameObject gameObject { get { return null; } }
        public Transform transform { get { return null; } }
        public Component GetComponent(System.Type type) { return null; }
        public Component GetComponentInChildren(System.Type type) { return null; }
        public Component[] GetComponentsInChildren(System.Type type, bool includeInactive) { return null; }
        public Collider collider { get { return null; } }
        public new static Object[] FindObjectsOfType(System.Type type) { return null; }
    }

    public class Behaviour : Component {}
    public class MonoBehaviour : Behaviour
    {
        public void StopAllCoroutines() {}
    }

    public class GameObject : Object
    {
        public bool activeInHierarchy { get { return false; } }
        public Transform transform { get { return null; } }
        public Component GetComponent(System.Type type) { return null; }
        public Component GetComponentInChildren(System.Type type) { return null; }
        public Component[] GetComponentsInChildren(System.Type type, bool includeInactive) { return null; }
        public Collider collider { get { return null; } }
    }

    public class Collider : Component
    {
        public bool enabled { get { return false; } set {} }
        public Bounds bounds { get { return new Bounds(); } }
    }

    public struct Bounds
    {
        public Vector3 min { get { return new Vector3(); } }
        public Vector3 max { get { return new Vector3(); } }
    }

    public class Transform : Component
    {
        public Transform parent { get { return null; } set {} }
        public Vector3 position { get { return new Vector3(); } set {} }
        public Vector3 localPosition { get { return new Vector3(); } set {} }
        public Vector3 localScale { get { return new Vector3(); } set {} }
        public Vector3 lossyScale { get { return new Vector3(); } }
        public Quaternion localRotation { get { return new Quaternion(); } set {} }
        public Transform Find(string name) { return null; }
        public bool IsChildOf(Transform parent) { return false; }
        public Vector3 InverseTransformPoint(Vector3 position) { return new Vector3(); }
    }

    public struct Vector2
    {
        public float x;
        public float y;
    }

    public struct Vector3
    {
        public float x;
        public float y;
        public float z;
        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }
        public float sqrMagnitude { get { return 0f; } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(); }
    }

    public struct Quaternion {}

    public struct Rect
    {
        public Rect(float x, float y, float width, float height) {}
    }

    public class GUI
    {
        public static void Label(Rect position, string text) {}
        public static bool Button(Rect position, string text) { return false; }
    }

    public class Screen
    {
        public static int width { get { return 0; } }
        public static int height { get { return 0; } }
    }

    public class Time
    {
        public static float timeScale { get { return 0f; } set {} }
        public static float realtimeSinceStartup { get { return 0f; } }
        public static int frameCount { get { return 0; } }
        public static float deltaTime { get { return 0f; } }
    }

    public class Camera : Behaviour
    {
        public static Camera main { get { return null; } }
        public Vector3 WorldToScreenPoint(Vector3 position) { return new Vector3(); }
    }

    public enum KeyCode
    {
        F8 = 289,
        F9 = 290
    }

    public class Input
    {
        public static bool GetKeyDown(KeyCode key) { return false; }
    }

    public class AudioClip : Object {}

    public class AudioSource : Behaviour
    {
        public bool isPlaying { get { return false; } }
        public AudioClip clip { get { return null; } }
        public float pitch { get { return 0f; } set {} }
        public float volume { get { return 0f; } set {} }
        public float time { get { return 0f; } set {} }
    }
}
