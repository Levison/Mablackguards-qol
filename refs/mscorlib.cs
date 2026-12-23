// Compile-only stand-in for the Unity 4 mscorlib. The release build retargets
// the finished plugin to the game runtime: mscorlib 2.0.0.0, token b77a5c561934e089.
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]

namespace System
{
    public class Object
    {
        public Object() {}
        public virtual string ToString() { return null; }
        public virtual bool Equals(object obj) { return false; }
        public virtual int GetHashCode() { return 0; }
        public Type GetType() { return null; }
    }

    public abstract class ValueType : Object {}
    public abstract class Enum : ValueType {}
    public struct Void {}
    public struct Boolean {}
    public struct Char {}
    public struct SByte {}
    public struct Byte {}
    public struct Int16 {}
    public struct UInt16 {}
    public struct Int32 {}
    public struct UInt32 {}
    public struct Int64 {}
    public struct UInt64 {}
    public struct Single {}
    public struct Double {}
    public struct IntPtr {}
    public struct UIntPtr {}
    public struct Decimal {}
    public sealed class String : Object
    {
        public static readonly string Empty = null;
        public int Length { get { return 0; } }
        public static string Concat(string str0, string str1) { return null; }
        public static string Concat(object arg0, object arg1) { return null; }
        public static string Concat(object arg0, object arg1, object arg2) { return null; }
        public static string Concat(string[] values) { return null; }
        public static string Concat(object[] args) { return null; }
    }
    public abstract class Array : Object, ICloneable
    {
        public int Length { get { return 0; } }
        public object Clone() { return null; }
    }
    public interface ICloneable { object Clone(); }
    public class Type : Object {}
    public class Exception : Object {}
    public class Attribute : Object {}
    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class AttributeUsageAttribute : Attribute
    {
        public AttributeUsageAttribute(AttributeTargets validOn) { ValidOn = validOn; }
        public AttributeTargets ValidOn { get; private set; }
        public bool AllowMultiple { get { return false; } set {} }
        public bool Inherited { get { return false; } set {} }
    }
    public enum AttributeTargets
    {
        Assembly = 1,
        Class = 4,
        All = 32767
    }
    public class FlagsAttribute : Attribute {}
    public delegate void Action();
    public struct Nullable<T> where T : struct {}
    public class ParamArrayAttribute : Attribute {}
    public abstract class Delegate : Object {}
    public abstract class MulticastDelegate : Delegate {}
    public struct RuntimeTypeHandle {}
    public struct RuntimeFieldHandle {}
    public interface IDisposable { void Dispose(); }
}

namespace System.Collections
{
    public interface IEnumerable
    {
        IEnumerator GetEnumerator();
    }
    public interface IEnumerator
    {
        object Current { get; }
        bool MoveNext();
        void Reset();
    }
}

namespace System.Reflection
{
    public sealed class DefaultMemberAttribute : Attribute
    {
        public DefaultMemberAttribute(string memberName) {}
    }
    [AttributeUsage(AttributeTargets.Assembly, Inherited = false)]
    public sealed class AssemblyVersionAttribute : Attribute
    {
        public AssemblyVersionAttribute(string version) {}
    }
}

namespace System.Runtime.CompilerServices
{
    public static class RuntimeHelpers
    {
        public static void InitializeArray(Array array, RuntimeFieldHandle fldHandle) {}
    }
}

namespace System.Runtime.InteropServices
{
    public sealed class OutAttribute : Attribute {}
}
