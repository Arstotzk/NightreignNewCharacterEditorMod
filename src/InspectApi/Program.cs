using System;
using System.IO;
using System.Linq;
using System.Reflection;

class Program
{
    static void Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.WriteLine("usage: InspectApi <Andre.SoulsFormats.dll> [type-filter]");
            return;
        }
        var asm = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var types = asm.GetTypes().Where(t => t.IsPublic || t.IsNestedPublic).ToList();
        Console.WriteLine("TOTAL PUBLIC TYPES: " + types.Count);
        var filter = args.Length > 1 ? args[1] : "PARAM";
        foreach (var t in types.Where(t => t.FullName.Contains(filter, StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.FullName))
        {
            Console.WriteLine(t.FullName);
            foreach (var m in t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (m is MethodInfo mi && mi.IsSpecialName) continue;
                Console.WriteLine("    " + m.MemberType + " " + m);
            }
        }
    }
}
