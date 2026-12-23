using System;
using System.IO;
using Mono.Cecil;

internal static class Program
{
    private static readonly byte[] MscorlibToken = new byte[] { 0xb7, 0x7a, 0x5c, 0x56, 0x19, 0x34, 0xe0, 0x89 };

    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: RetargetPluginRefs <plugin.dll>");
            return 2;
        }

        var path = args[0];
        var temp = path + ".retarget";
        using (var asm = AssemblyDefinition.ReadAssembly(path))
        {
            foreach (var reference in asm.MainModule.AssemblyReferences)
            {
                if (reference.Name == "mscorlib")
                {
                    reference.Version = new Version(2, 0, 0, 0);
                    reference.PublicKeyToken = MscorlibToken;
                }
            }
            asm.Write(temp);
        }

        File.Copy(temp, path, true);
        File.Delete(temp);
        Console.WriteLine("Retargeted " + path + " to mscorlib 2.0.0.0");
        return 0;
    }
}
