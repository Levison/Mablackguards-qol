using System;
using System.Collections.Generic;
using System.IO;
using Mono.Cecil;

internal static class Program
{
    private static readonly byte[] MscorlibToken = new byte[] { 0xb7, 0x7a, 0x5c, 0x56, 0x19, 0x34, 0xe0, 0x89 };

    private static int Main(string[] args)
    {
        string mscorlibTypesPath = null;
        string unityTypesPath = null;
        string mscorlibMembersPath = null;
        string unityMembersPath = null;
        string bepinexPath = null;
        string resolveDir = null;
        string stubMscorlib = null;
        string stubUnity = null;
        var plugins = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg == "--mscorlib-types" && i + 1 < args.Length) mscorlibTypesPath = args[++i];
            else if (arg == "--unityengine-types" && i + 1 < args.Length) unityTypesPath = args[++i];
            else if (arg == "--mscorlib-members" && i + 1 < args.Length) mscorlibMembersPath = args[++i];
            else if (arg == "--unityengine-members" && i + 1 < args.Length) unityMembersPath = args[++i];
            else if (arg == "--bepinex" && i + 1 < args.Length) bepinexPath = args[++i];
            else if (arg == "--resolve-dir" && i + 1 < args.Length) resolveDir = args[++i];
            else if (arg == "--stub-mscorlib" && i + 1 < args.Length) stubMscorlib = args[++i];
            else if (arg == "--stub-unityengine" && i + 1 < args.Length) stubUnity = args[++i];
            else if (arg.StartsWith("--"))
            {
                Console.Error.WriteLine("Unknown argument: " + arg);
                return 2;
            }
            else plugins.Add(arg);
        }

        if (mscorlibTypesPath == null || unityTypesPath == null || mscorlibMembersPath == null || unityMembersPath == null || bepinexPath == null || plugins.Count == 0)
        {
            Console.Error.WriteLine("Usage: VerifyPluginRefs --mscorlib-types <file> --unityengine-types <file> --mscorlib-members <file> --unityengine-members <file> --bepinex <BepInEx.dll> [--resolve-dir <dir>] [--stub-mscorlib <dll>] [--stub-unityengine <dll>] <plugin.dll>...");
            return 2;
        }

        var errors = new List<string>();
        HashSet<string> mscorlibTypes = LoadAllowlist(mscorlibTypesPath, errors);
        HashSet<string> unityTypes = LoadAllowlist(unityTypesPath, errors);
        MemberAllowlist mscorlibMembers = MemberAllowlist.Load(mscorlibMembersPath, errors);
        MemberAllowlist unityMembers = MemberAllowlist.Load(unityMembersPath, errors);
        if (mscorlibTypes.Contains("System.Assembly"))
            errors.Add(mscorlibTypesPath + " lists System.Assembly, which does not exist in Unity 4 / Mono 2.0 mscorlib.");
        if (!mscorlibTypes.Contains("System.Reflection.Assembly"))
            errors.Add(mscorlibTypesPath + " is missing System.Reflection.Assembly.");
        if (mscorlibTypes.Contains("System.Action"))
            errors.Add(mscorlibTypesPath + " lists System.Action, which does not exist in Unity 4 / Mono 2.0 mscorlib.");
        if (!mscorlibMembers.ContainsMethod("System.Collections.Generic.Dictionary`2", "GetEnumerator", "System.Collections.Generic.Dictionary`2/Enumerator<!0,!1>", ""))
            errors.Add(mscorlibMembersPath + " is missing Dictionary<,>.GetEnumerator returning Dictionary<,>.Enumerator.");
        if (mscorlibMembers.ContainsMethod("System.Collections.Generic.Dictionary`2", "GetEnumerator", "System.Collections.Generic.IEnumerator`1<System.Collections.Generic.KeyValuePair`2<!0,!1>>", ""))
            errors.Add(mscorlibMembersPath + " still lists the mismatched Dictionary<,>.GetEnumerator signature that returns IEnumerator<KeyValuePair<,>>.");

        if (stubMscorlib != null)
            CheckStubAssembly(stubMscorlib, mscorlibTypes, mscorlibMembers, "mscorlib stub", errors);
        if (stubUnity != null)
            CheckStubAssembly(stubUnity, unityTypes, unityMembers, "UnityEngine stub", errors);

        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(bepinexPath)));
        if (resolveDir != null)
            resolver.AddSearchDirectory(resolveDir);

        AssemblyDefinition bepinex = ReadAssembly(bepinexPath, resolver, errors);
        AssemblyDefinition runtimeMscorlib = null;
        AssemblyDefinition runtimeUnity = null;
        AssemblyDefinition runtimeSystem = null;
        if (resolveDir != null)
        {
            runtimeMscorlib = TryRead(Path.Combine(resolveDir, "mscorlib.dll"), resolver, errors);
            runtimeUnity = TryRead(Path.Combine(resolveDir, "UnityEngine.dll"), resolver, errors);
            runtimeSystem = TryRead(Path.Combine(resolveDir, "System.dll"), resolver, errors);
        }

        for (int i = 0; i < plugins.Count; i++)
            VerifyPlugin(plugins[i], mscorlibTypes, unityTypes, mscorlibMembers, unityMembers, bepinex, runtimeMscorlib, runtimeUnity, runtimeSystem, resolver, errors);

        Dispose(bepinex);
        Dispose(runtimeMscorlib);
        Dispose(runtimeUnity);
        Dispose(runtimeSystem);

        if (errors.Count > 0)
        {
            for (int i = 0; i < errors.Count; i++)
                Console.Error.WriteLine(errors[i]);
            Console.Error.WriteLine("Plugin reference verification failed with " + errors.Count + " error(s).");
            return 1;
        }

        Console.WriteLine("Verified plugin TypeRefs and MemberRef signatures against Unity 4 / Mono 2.0.");
        return 0;
    }

    private static void VerifyPlugin(
        string path,
        HashSet<string> mscorlibTypes,
        HashSet<string> unityTypes,
        MemberAllowlist mscorlibMembers,
        MemberAllowlist unityMembers,
        AssemblyDefinition bepinex,
        AssemblyDefinition runtimeMscorlib,
        AssemblyDefinition runtimeUnity,
        AssemblyDefinition runtimeSystem,
        IAssemblyResolver resolver,
        List<string> errors)
    {
        if (!File.Exists(path))
        {
            errors.Add("Plugin not found: " + path);
            return;
        }

        AssemblyDefinition plugin = ReadAssembly(path, resolver, errors);
        if (plugin == null)
            return;

        string pluginName = Path.GetFileName(path);
        bool sawMscorlib = false;
        foreach (AssemblyNameReference reference in plugin.MainModule.AssemblyReferences)
        {
            if (reference.Name == "mscorlib")
            {
                sawMscorlib = true;
                if (reference.Version == null || reference.Version.Major != 2 || reference.Version.Minor != 0)
                    errors.Add(pluginName + " references mscorlib " + reference.Version + "; expected 2.0.0.0.");
                if (!TokenEquals(reference.PublicKeyToken, MscorlibToken))
                    errors.Add(pluginName + " mscorlib public key token is not b77a5c561934e089.");
            }
        }
        if (!sawMscorlib)
            errors.Add(pluginName + " has no mscorlib assembly reference.");

        foreach (TypeReference typeRef in plugin.MainModule.GetTypeReferences())
        {
            string fullName = typeRef.FullName;
            if (fullName == "System.Assembly" || fullName.StartsWith("System.Assembly/", StringComparison.Ordinal) || fullName.StartsWith("System.Assembly`", StringComparison.Ordinal))
            {
                errors.Add(pluginName + " has invalid TypeRef System.Assembly. Use System.Reflection.Assembly.");
                continue;
            }

            string scope = GetScopeName(typeRef);
            if (scope == "mscorlib")
            {
                if (!mscorlibTypes.Contains(fullName))
                    errors.Add(pluginName + " TypeRef " + fullName + " is not in the Unity 4 / Mono 2.0 mscorlib allowlist.");
                if (runtimeMscorlib != null && FindType(runtimeMscorlib, fullName) == null)
                    errors.Add(pluginName + " TypeRef " + fullName + " does not exist in the game mscorlib.");
            }
            else if (scope == "UnityEngine")
            {
                if (!unityTypes.Contains(fullName))
                    errors.Add(pluginName + " TypeRef " + fullName + " is not in the Unity 4 UnityEngine allowlist.");
                if (runtimeUnity != null && FindType(runtimeUnity, fullName) == null)
                    errors.Add(pluginName + " TypeRef " + fullName + " does not exist in the game UnityEngine.");
            }
            else if (scope == "BepInEx")
            {
                if (bepinex != null && FindType(bepinex, fullName) == null)
                    errors.Add(pluginName + " TypeRef " + fullName + " does not exist in BepInEx.");
            }
            else if (scope == "System")
            {
                if (runtimeSystem != null && FindType(runtimeSystem, fullName) == null)
                    errors.Add(pluginName + " TypeRef " + fullName + " does not exist in the game System.dll.");
            }
            else if (scope != plugin.Name.Name)
            {
                errors.Add(pluginName + " TypeRef " + fullName + " has unexpected scope " + scope + ".");
            }
        }

        foreach (MemberReference member in plugin.MainModule.GetMemberReferences())
        {
            TypeReference declaring = GetElementType(member.DeclaringType);
            if (declaring == null)
                continue;
            string fullName = declaring.FullName;
            if (fullName == "System.Assembly" || (member.FullName != null && member.FullName.IndexOf("System.Assembly", StringComparison.Ordinal) >= 0))
                errors.Add(pluginName + " has invalid MemberRef " + member.FullName + ".");

            string scope = GetScopeName(declaring);
            if (scope == plugin.Name.Name)
                continue;

            MethodReference method = member as MethodReference;
            FieldReference field = member as FieldReference;
            if (method == null && field == null)
                continue;

            if (scope == "mscorlib")
            {
                if (!MatchAllowlist(mscorlibMembers, member, method, field))
                    errors.Add(pluginName + " MemberRef " + FormatMember(member) + " does not match a Unity 4 / Mono 2.0 mscorlib signature.");
            }
            else if (scope == "UnityEngine")
            {
                if (!MatchAllowlist(unityMembers, member, method, field))
                    errors.Add(pluginName + " MemberRef " + FormatMember(member) + " does not match a Unity 4 UnityEngine signature.");
            }

            AssemblyDefinition runtime = null;
            if (scope == "mscorlib") runtime = runtimeMscorlib;
            else if (scope == "UnityEngine") runtime = runtimeUnity;
            else if (scope == "System") runtime = runtimeSystem;
            else if (scope == "BepInEx") runtime = bepinex;
            if (runtime == null)
                continue;

            TypeDefinition typeDef = FindType(runtime, fullName);
            if (typeDef == null)
            {
                errors.Add(pluginName + " MemberRef " + member.FullName + " declaring type is missing from " + scope + ".");
                continue;
            }
            if (!HasMatchingMember(typeDef, member))
                errors.Add(pluginName + " MemberRef " + FormatMember(member) + " was not found on " + fullName + " in " + scope + ".");
        }

        plugin.Dispose();
        Console.WriteLine("Checked " + pluginName);
    }

    private static bool MatchAllowlist(MemberAllowlist allowlist, MemberReference member, MethodReference method, FieldReference field)
    {
        TypeReference declaring = GetElementType(member.DeclaringType);
        if (declaring == null)
            return false;
        if (method != null)
            return allowlist.ContainsMethod(declaring.FullName, method.Name, Canon(method.ReturnType), CanonParams(method));
        return allowlist.ContainsField(declaring.FullName, field.Name, Canon(field.FieldType));
    }

    private static bool HasMatchingMember(TypeDefinition type, MemberReference member)
    {
        MethodReference method = member as MethodReference;
        FieldReference field = member as FieldReference;
        TypeDefinition current = type;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (current != null)
        {
            if (!seen.Add(current.FullName))
                break;
            if (method != null)
            {
                foreach (MethodDefinition candidate in current.Methods)
                {
                    if (MethodSignaturesMatch(candidate, method))
                        return true;
                }
            }
            else if (field != null)
            {
                foreach (FieldDefinition candidate in current.Fields)
                {
                    if (candidate.Name == field.Name && Canon(candidate.FieldType) == Canon(field.FieldType))
                        return true;
                }
            }

            foreach (InterfaceImplementation iface in current.Interfaces)
            {
                TypeDefinition resolved = null;
                try { resolved = iface.InterfaceType.Resolve(); }
                catch (Exception) { }
                if (resolved != null && resolved.FullName != current.FullName && HasMatchingMember(resolved, member))
                    return true;
            }

            if (current.BaseType == null)
                break;
            try { current = current.BaseType.Resolve(); }
            catch (Exception) { break; }
        }
        return false;
    }

    private static bool MethodSignaturesMatch(MethodDefinition runtime, MethodReference wanted)
    {
        if (runtime.Name != wanted.Name)
            return false;
        if (runtime.Parameters.Count != wanted.Parameters.Count)
            return false;
        if (runtime.GenericParameters.Count != wanted.GenericParameters.Count)
            return false;
        if (Canon(runtime.ReturnType) != Canon(wanted.ReturnType))
            return false;
        for (int i = 0; i < runtime.Parameters.Count; i++)
        {
            if (Canon(runtime.Parameters[i].ParameterType) != Canon(wanted.Parameters[i].ParameterType))
                return false;
        }
        return true;
    }

    private static void CheckStubAssembly(string path, HashSet<string> allowlist, MemberAllowlist members, string label, List<string> errors)
    {
        if (!File.Exists(path))
        {
            errors.Add(label + " not found: " + path);
            return;
        }

        AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(path);
        foreach (TypeDefinition type in asm.MainModule.Types)
            CheckStubType(type, allowlist, members, label, errors);
        asm.Dispose();
    }

    private static void CheckStubType(TypeDefinition type, HashSet<string> allowlist, MemberAllowlist members, string label, List<string> errors)
    {
        if (type.Name == "<Module>")
            return;
        if (type.FullName == "System.Assembly")
            errors.Add(label + " exports System.Assembly. Unity 4 / Mono 2.0 uses System.Reflection.Assembly.");
        else if (!allowlist.Contains(type.FullName))
            errors.Add(label + " exports " + type.FullName + ", which is not on the runtime allowlist.");

        foreach (MethodDefinition method in type.Methods)
        {
            if (!method.IsPublic)
                continue;
            if (method.IsConstructor)
                continue;
            if (!members.ContainsMethod(type.FullName, method.Name, Canon(method.ReturnType), CanonParams(method)))
                errors.Add(label + " method " + type.FullName + "::" + method.Name + " signature " + Canon(method.ReturnType) + " " + method.Name + "(" + CanonParams(method) + ") does not match Unity 4 / Mono 2.0.");
        }
        foreach (FieldDefinition field in type.Fields)
        {
            if (!field.IsPublic)
                continue;
            if (!members.ContainsField(type.FullName, field.Name, Canon(field.FieldType)))
                errors.Add(label + " field " + type.FullName + "::" + field.Name + " type " + Canon(field.FieldType) + " does not match Unity 4 / Mono 2.0.");
        }

        foreach (TypeDefinition nested in type.NestedTypes)
            CheckStubType(nested, allowlist, members, label, errors);
    }

    private static HashSet<string> LoadAllowlist(string path, List<string> errors)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            errors.Add("Allowlist not found: " + path);
            return set;
        }

        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#"))
                continue;
            set.Add(line);
        }
        return set;
    }

    private static AssemblyDefinition ReadAssembly(string path, IAssemblyResolver resolver, List<string> errors)
    {
        try
        {
            return AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = resolver });
        }
        catch (Exception ex)
        {
            errors.Add("Could not read " + path + ": " + ex.Message);
            return null;
        }
    }

    private static AssemblyDefinition TryRead(string path, IAssemblyResolver resolver, List<string> errors)
    {
        if (!File.Exists(path))
            return null;
        return ReadAssembly(path, resolver, errors);
    }

    private static TypeDefinition FindType(AssemblyDefinition assembly, string fullName)
    {
        if (assembly == null)
            return null;
        TypeDefinition type = assembly.MainModule.GetType(fullName);
        if (type != null)
            return type;
        foreach (TypeDefinition candidate in assembly.MainModule.Types)
        {
            TypeDefinition nested = FindNested(candidate, fullName);
            if (nested != null)
                return nested;
        }
        return null;
    }

    private static TypeDefinition FindNested(TypeDefinition type, string fullName)
    {
        if (type.FullName == fullName)
            return type;
        foreach (TypeDefinition nested in type.NestedTypes)
        {
            TypeDefinition found = FindNested(nested, fullName);
            if (found != null)
                return found;
        }
        return null;
    }

    private static TypeReference GetElementType(TypeReference type)
    {
        while (type is TypeSpecification)
            type = ((TypeSpecification)type).ElementType;
        return type;
    }

    private static string GetScopeName(TypeReference type)
    {
        type = GetElementType(type);
        if (type == null || type.Scope == null)
            return "";
        AssemblyNameReference assembly = type.Scope as AssemblyNameReference;
        if (assembly != null)
            return assembly.Name;
        ModuleDefinition module = type.Scope as ModuleDefinition;
        if (module != null && module.Assembly != null)
            return module.Assembly.Name.Name;
        return type.Scope.Name;
    }

    private static string CanonParams(MethodReference method)
    {
        var parts = new List<string>();
        foreach (ParameterDefinition p in method.Parameters)
            parts.Add(Canon(p.ParameterType));
        return string.Join(",", parts.ToArray());
    }

    private static string Canon(TypeReference type)
    {
        if (type == null)
            return "";
        GenericParameter gp = type as GenericParameter;
        if (gp != null)
            return (gp.Type == GenericParameterType.Method ? "!!" : "!") + gp.Position;

        GenericInstanceType git = type as GenericInstanceType;
        if (git != null)
        {
            var args = new List<string>();
            foreach (TypeReference arg in git.GenericArguments)
                args.Add(Canon(arg));
            return git.ElementType.FullName + "<" + string.Join(",", args.ToArray()) + ">";
        }

        ArrayType array = type as ArrayType;
        if (array != null)
            return Canon(array.ElementType) + "[]";

        ByReferenceType byref = type as ByReferenceType;
        if (byref != null)
            return Canon(byref.ElementType) + "&";

        PointerType ptr = type as PointerType;
        if (ptr != null)
            return Canon(ptr.ElementType) + "*";

        return type.FullName;
    }

    private static string FormatMember(MemberReference member)
    {
        MethodReference method = member as MethodReference;
        if (method != null)
            return Canon(method.ReturnType) + " " + method.DeclaringType.FullName + "::" + method.Name + "(" + CanonParams(method) + ")";
        FieldReference field = member as FieldReference;
        if (field != null)
            return Canon(field.FieldType) + " " + field.DeclaringType.FullName + "::" + field.Name;
        return member.FullName;
    }

    private static bool TokenEquals(byte[] actual, byte[] expected)
    {
        if (actual == null || actual.Length != expected.Length)
            return false;
        for (int i = 0; i < expected.Length; i++)
        {
            if (actual[i] != expected[i])
                return false;
        }
        return true;
    }

    private static void Dispose(AssemblyDefinition assembly)
    {
        if (assembly != null)
            assembly.Dispose();
    }

    private sealed class MemberAllowlist
    {
        private readonly HashSet<string> methods = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> fields = new HashSet<string>(StringComparer.Ordinal);

        public static MemberAllowlist Load(string path, List<string> errors)
        {
            var list = new MemberAllowlist();
            if (!File.Exists(path))
            {
                errors.Add("Member allowlist not found: " + path);
                return list;
            }

            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                    continue;
                string[] parts = line.Split('|');
                if (parts.Length < 5)
                {
                    errors.Add(path + " has a malformed member line: " + line);
                    continue;
                }
                if (parts[1] == "M")
                {
                    string parameters = parts.Length > 5 ? parts[5] : "";
                    list.methods.Add(parts[2] + "|" + parts[3] + "|" + parts[4] + "|" + parameters);
                }
                else if (parts[1] == "F")
                    list.fields.Add(parts[2] + "|" + parts[3] + "|" + parts[4]);
            }
            return list;
        }

        public bool ContainsMethod(string declaringType, string name, string returnType, string parameters)
        {
            return methods.Contains(declaringType + "|" + name + "|" + returnType + "|" + parameters);
        }

        public bool ContainsField(string declaringType, string name, string fieldType)
        {
            return fields.Contains(declaringType + "|" + name + "|" + fieldType);
        }
    }
}
