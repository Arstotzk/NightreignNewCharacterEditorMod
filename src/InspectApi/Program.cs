using System;
using System.Linq;
using System.Reflection;

class Program
{
    static void Main(string[] args)
    {
        var asm = Assembly.LoadFrom(@"D:\OtherProjects\NightreignNewCharacterEditorMod\tools\Smithbox\Andre.SoulsFormats.dll");
        var types = asm.GetTypes().Where(t => t.IsPublic || t.IsNestedPublic).ToList();
        Console.WriteLine("TOTAL PUBLIC TYPES: " + types.Count);
        var filter = args.Length > 0 ? args[0] : "PARAM";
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
