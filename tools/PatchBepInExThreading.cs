using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: PatchBepInExThreading <BepInEx.dll>");
            return 2;
        }

        var path = args[0];
        var temp = path + ".patched";
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(path));

        using (var asm = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = resolver }))
        {
            var type = asm.MainModule.GetType("BepInEx.Bootstrap.Chainloader");
            if (type == null)
            {
                Console.Error.WriteLine("Chainloader type not found");
                return 3;
            }

            var method = type.Methods.FirstOrDefault(m => m.Name == "Initialize" && m.HasBody);
            if (method == null)
            {
                Console.Error.WriteLine("Chainloader.Initialize not found");
                return 4;
            }

            Instruction call = null;
            foreach (var ins in method.Body.Instructions)
            {
                var methodRef = ins.Operand as MethodReference;
                if (ins.OpCode == OpCodes.Call && methodRef != null && methodRef.Name == "Initialize" && methodRef.DeclaringType.Name == "ThreadingHelper")
                {
                    call = ins;
                    break;
                }
            }

            if (call == null)
            {
                Console.WriteLine("ThreadingHelper.Initialize is already skipped or was not found.");
                return 0;
            }

            var il = method.Body.GetILProcessor();
            il.Replace(call, il.Create(OpCodes.Nop));
            asm.Write(temp);
        }

        File.Copy(temp, path, true);
        File.Delete(temp);
        Console.WriteLine("Patched " + path + " to skip ThreadingHelper.Initialize");
        return 0;
    }
}
