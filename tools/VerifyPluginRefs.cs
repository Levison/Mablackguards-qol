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

        if (mscorlibTypesPath == null || unityTypesPath == null || bepinexPath == null || plugins.Count == 0)
        {
            Console.Error.WriteLine("Usage: VerifyPluginRefs --mscorlib-types <file> --unityengine-types <file> --bepinex <BepInEx.dll> [--resolve-dir <dir>] [--stub-mscorlib <dll>] [--stub-unityengine <dll>] <plugin.dll>...");
            return 2;
        }

        var errors = new List<string>();
        HashSet<string> mscorlibTypes = LoadAllowlist(mscorlibTypesPath, errors);
        HashSet<string> unityTypes = LoadAllowlist(unityTypesPath, errors);
        if (mscorlibTypes.Contains("System.Assembly"))
            errors.Add(mscorlibTypesPath + " lists System.Assembly, which does not exist in Unity 4 / Mono 2.0 mscorlib.");
        if (!mscorlibTypes.Contains("System.Reflection.Assembly"))
            errors.Add(mscorlibTypesPath + " is missing System.Reflection.Assembly.");

        if (stubMscorlib != null)
            CheckExportedTypes(stubMscorlib, mscorlibTypes, "mscorlib stub", errors);
        if (stubUnity != null)
            CheckExportedTypes(stubUnity, unityTypes, "UnityEngine stub", errors);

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
            VerifyPlugin(plugins[i], mscorlibTypes, unityTypes, bepinex, runtimeMscorlib, runtimeUnity, runtimeSystem, resolver, errors);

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

        Console.WriteLine("Verified plugin TypeRefs against Unity 4 / Mono 2.0.");
        return 0;
    }

    private static void VerifyPlugin(
        string path,
        HashSet<string> mscorlibTypes,
        HashSet<string> unityTypes,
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
            if (!HasMember(typeDef, member))
                errors.Add(pluginName + " MemberRef " + member.Name + " was not found on " + fullName + " in " + scope + ".");
        }

        plugin.Dispose();
        Console.WriteLine("Checked " + pluginName);
    }

    private static bool HasMember(TypeDefinition type, MemberReference member)
    {
        TypeDefinition current = type;
        while (current != null)
        {
            if (member is MethodReference)
            {
                foreach (MethodDefinition method in current.Methods)
                {
                    if (method.Name == member.Name)
                        return true;
                }
            }
            else if (member is FieldReference)
            {
                foreach (FieldDefinition field in current.Fields)
                {
                    if (field.Name == member.Name)
                        return true;
                }
            }
            else return true;

            if (current.BaseType == null)
                break;
            try
            {
                current = current.BaseType.Resolve();
            }
            catch (Exception)
            {
                break;
            }
        }
        return false;
    }

    private static void CheckExportedTypes(string path, HashSet<string> allowlist, string label, List<string> errors)
    {
        if (!File.Exists(path))
        {
            errors.Add(label + " not found: " + path);
            return;
        }

        AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(path);
        foreach (TypeDefinition type in asm.MainModule.Types)
        {
            CheckExportedType(type, allowlist, label, errors);
        }
        asm.Dispose();
    }

    private static void CheckExportedType(TypeDefinition type, HashSet<string> allowlist, string label, List<string> errors)
    {
        if (type.Name == "<Module>")
            return;
        if (type.FullName == "System.Assembly")
            errors.Add(label + " exports System.Assembly. Unity 4 / Mono 2.0 uses System.Reflection.Assembly.");
        else if (!allowlist.Contains(type.FullName))
            errors.Add(label + " exports " + type.FullName + ", which is not on the runtime allowlist.");

        foreach (TypeDefinition nested in type.NestedTypes)
            CheckExportedType(nested, allowlist, label, errors);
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
}
