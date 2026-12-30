// Compile-only stand-in for the Unity 4 mscorlib. The release build retargets
// the finished plugin to the game runtime: mscorlib 2.0.0.0, token b77a5c561934e089.
// Keep every type in the same namespace as the game runtime. Assembly belongs
// in System.Reflection; System.Assembly does not exist and throws TypeLoadException.
// Dictionary and List GetEnumerator return nested Enumerator structs. A stub that
// returns IEnumerator<T> compiles, then throws MissingMethodException in the game.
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
        public static bool ReferenceEquals(object objA, object objB) { return false; }
    }

    public abstract class ValueType : Object {}
    public abstract class Enum : ValueType {}
    public struct Void {}
    public struct Boolean
    {
        public override string ToString() { return null; }
    }
    public struct Char {}
    public struct SByte {}
    public struct Byte {}
    public struct Int16 {}
    public struct UInt16 {}
    public struct Int32
    {
        public override string ToString() { return null; }
        public string ToString(string format) { return null; }
    }
    public struct UInt32 {}
    public struct Int64 {}
    public struct UInt64 {}
    public struct Single
    {
        public override string ToString() { return null; }
        public string ToString(string format) { return null; }
    }
    public struct Double {}
    public struct IntPtr {}
    public struct UIntPtr {}
    public struct Decimal {}
    public sealed class String : Object
    {
        public static readonly string Empty = null;
        public int Length { get { return 0; } }
        public static bool IsNullOrEmpty(string value) { return false; }
        public static string Concat(string str0, string str1) { return null; }
        public static string Concat(string str0, string str1, string str2) { return null; }
        public static string Concat(string str0, string str1, string str2, string str3) { return null; }
        public static string Concat(object arg0, object arg1) { return null; }
        public static string Concat(object arg0, object arg1, object arg2) { return null; }
        public static string Concat(object arg0, object arg1, object arg2, object arg3) { return null; }
        public static string Concat(string[] values) { return null; }
        public static string Concat(object[] args) { return null; }
        public override bool Equals(object obj) { return false; }
        public override int GetHashCode() { return 0; }
        public static bool operator ==(string a, string b) { return false; }
        public static bool operator !=(string a, string b) { return false; }
        public int IndexOf(char value) { return 0; }
        public int IndexOf(string value) { return 0; }
        public string[] Split(char[] separator) { return null; }
        public bool Contains(string value) { return false; }
        public string ToLowerInvariant() { return null; }
    }
    public abstract class Array : Object, ICloneable
    {
        public int Length { get { return 0; } }
        public object Clone() { return null; }
    }
    public interface ICloneable { object Clone(); }
    public class Type : Object
    {
        public string Name { get { return null; } }
        public string FullName { get { return null; } }
        public Type BaseType { get { return null; } }
        public bool IsAssignableFrom(Type c) { return false; }
        public bool IsInstanceOfType(object o) { return false; }
        public System.Reflection.FieldInfo GetField(string name, System.Reflection.BindingFlags bindingAttr) { return null; }
        public System.Reflection.PropertyInfo GetProperty(string name, System.Reflection.BindingFlags bindingAttr) { return null; }
        public System.Reflection.MethodInfo GetMethod(string name, System.Reflection.BindingFlags bindingAttr) { return null; }
        public System.Reflection.MethodInfo GetMethod(string name, Type[] types) { return null; }
        public System.Reflection.MethodInfo GetMethod(string name, System.Reflection.BindingFlags bindingAttr, System.Reflection.Binder binder, Type[] types, System.Reflection.ParameterModifier[] modifiers) { return null; }
        public System.Reflection.MethodInfo[] GetMethods(System.Reflection.BindingFlags bindingAttr) { return null; }
        public static Type GetType(string typeName, bool throwOnError) { return null; }
        public static Type GetTypeFromHandle(RuntimeTypeHandle handle) { return null; }
    }
    public class Exception : Object
    {
        public string Message { get { return null; } }
    }
    public class MissingMethodException : Exception
    {
        public MissingMethodException() {}
        public MissingMethodException(string message) {}
    }
    public class Attribute : Object {}
    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class AttributeUsageAttribute : Attribute
    {
        public AttributeUsageAttribute(AttributeTargets validOn) {}
        public AttributeTargets ValidOn { get { return 0; } }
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
    public struct Nullable<T> where T : struct {}
    public class ParamArrayAttribute : Attribute {}
    public abstract class Delegate : Object
    {
        public object Target { get { return null; } }
        public System.Reflection.MethodInfo Method { get { return null; } }
        public static Delegate Combine(Delegate a, Delegate b) { return null; }
        public static Delegate CreateDelegate(Type type, object firstArgument, System.Reflection.MethodInfo method) { return null; }
        public static Delegate CreateDelegate(Type type, System.Reflection.MethodInfo method) { return null; }
        public Delegate[] GetInvocationList() { return null; }
    }
    public abstract class MulticastDelegate : Delegate {}
    public struct RuntimeTypeHandle {}
    public struct RuntimeFieldHandle {}
    public interface IDisposable { void Dispose(); }
    public static class Math
    {
        public static float Abs(float value) { return 0f; }
        public static int Abs(int value) { return 0; }
        public static double Abs(double value) { return 0d; }
        public static double Pow(double x, double y) { return 0d; }
        public static double Log(double value) { return 0d; }
    }
    public static class Activator
    {
        public static object CreateInstance(Type type, object[] args) { return null; }
    }
    public sealed class AppDomain
    {
        public static AppDomain CurrentDomain { get { return null; } }
        public System.Reflection.Assembly[] GetAssemblies() { return null; }
    }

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
    public interface ICollection : IEnumerable
    {
        int Count { get; }
    }
    public interface IDictionary : ICollection
    {
        object this[object key] { get; set; }
        ICollection Keys { get; }
    }
    public class ArrayList : ICollection
    {
        public ArrayList() {}
        public ArrayList(ICollection c) {}
        public int Count { get { return 0; } }
        public object this[int index] { get { return null; } set {} }
        public IEnumerator GetEnumerator() { return null; }
    }
}

namespace System.Collections.Generic
{
    public interface IEnumerable<T> : IEnumerable
    {
        new IEnumerator<T> GetEnumerator();
    }
    public interface IEnumerator<T> : IDisposable, IEnumerator
    {
        new T Current { get; }
    }

    public struct KeyValuePair<TKey, TValue>
    {
        public TKey Key { get { return default(TKey); } }
        public TValue Value { get { return default(TValue); } }
    }

    public class List<T> : IEnumerable<T>
    {
        public List() {}
        public int Count { get { return 0; } }
        public T this[int index] { get { return default(T); } set {} }
        public void Add(T item) {}
        // Unity 4 / Mono 2.0 List<T>.GetEnumerator returns the nested Enumerator struct,
        // not IEnumerator<T>. A mismatched MemberRef throws MissingMethodException.
        public Enumerator GetEnumerator() { return new Enumerator(); }
        IEnumerator<T> IEnumerable<T>.GetEnumerator() { return GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }

        public struct Enumerator : IEnumerator<T>
        {
            public T Current { get { return default(T); } }
            object IEnumerator.Current { get { return null; } }
            public bool MoveNext() { return false; }
            public void Dispose() {}
            void IEnumerator.Reset() {}
        }
    }

    public class Dictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>>
    {
        public Dictionary() {}
        public int Count { get { return 0; } }
        public TValue this[TKey key] { get { return default(TValue); } set {} }
        public void Add(TKey key, TValue value) {}
        public void Clear() {}
        public bool ContainsKey(TKey key) { return false; }
        public bool TryGetValue(TKey key, out TValue value)
        {
            value = default(TValue);
            return false;
        }
        public bool Remove(TKey key) { return false; }
        // Unity 4 / Mono 2.0 Dictionary<TKey,TValue>.GetEnumerator returns the nested
        // Enumerator struct. Returning IEnumerator<KeyValuePair<TKey,TValue>> compiles
        // against a modern stub shape and throws MissingMethodException in the game.
        public Enumerator GetEnumerator() { return new Enumerator(); }
        IEnumerator<KeyValuePair<TKey, TValue>> IEnumerable<KeyValuePair<TKey, TValue>>.GetEnumerator() { return GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }

        public struct Enumerator : IEnumerator<KeyValuePair<TKey, TValue>>
        {
            public KeyValuePair<TKey, TValue> Current { get { return default(KeyValuePair<TKey, TValue>); } }
            object IEnumerator.Current { get { return null; } }
            public bool MoveNext() { return false; }
            public void Dispose() {}
            void IEnumerator.Reset() {}
        }
    }
}

namespace System.Reflection
{
    public enum BindingFlags
    {
        Instance = 4,
        Static = 8,
        Public = 16,
        NonPublic = 32
    }
    public class ParameterModifier {}
    public abstract class Binder {}
    public class MemberInfo : Object
    {
        public string Name { get { return null; } }
    }
    public class FieldInfo : MemberInfo
    {
        public Type FieldType { get { return null; } }
        public object GetValue(object obj) { return null; }
        public void SetValue(object obj, object value) {}
    }
    public class PropertyInfo : MemberInfo
    {
        public Type PropertyType { get { return null; } }
        public bool CanRead { get { return false; } }
        public bool CanWrite { get { return false; } }
        public object GetValue(object obj, object[] index) { return null; }
        public void SetValue(object obj, object value, object[] index) {}
    }
    public abstract class MethodBase : MemberInfo
    {
        public ParameterInfo[] GetParameters() { return null; }
        public object Invoke(object obj, object[] parameters) { return null; }
    }
    public class MethodInfo : MethodBase
    {
        public Type ReturnType { get { return null; } }
    }
    public class ParameterInfo : Object {}
    // Unity 4 / Mono 2.0 mscorlib exposes Assembly in System.Reflection, not System.
    public class Assembly : Object
    {
        public Type GetType(string name, bool throwOnError) { return null; }
        public Type[] GetTypes() { return null; }
    }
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
