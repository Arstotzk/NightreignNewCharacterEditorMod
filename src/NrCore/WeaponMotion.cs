using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SoulsFormats;

namespace NrCore
{
    internal static class WeaponMotion
    {
        public static void Clone(HeroWeaponMotion motion, string sourceDir, string outDir, string work, string graphDonor)
        {
            if (motion.From == motion.Id || motion.Id is < 100 or > 999)
                throw new HeroBuildException("A combined weapon motion needs its own three-digit category");

            BND4 Read(string file)
            {
                var path = Path.Combine(outDir, file);
                if (!File.Exists(path)) path = Path.GetFullPath(Path.Combine(sourceDir, file));
                return OodleSupport.RunWithOodle(() => BND4.Read(path));
            }
            void Write(BND4 binder, string file)
            {
                var path = Path.Combine(outDir, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                OodleSupport.RunWithOodle(() => binder.Write(path));
            }

            const string TaeBinder = "chr/c0000.anibnd.dcx";
            const string HkxBinder = "chr/c0000_a6x.anibnd.dcx";
            const string BehaviorBinder = "chr/c0000.behbnd.dcx";
            string sourcePrefix = $"a{motion.From:D3}_", targetPrefix = $"a{motion.Id:D3}_";
            int difference = checked((motion.Id - motion.From) * 1000000);

            var events = Read(TaeBinder);
            var source = events.Files.Single(f => Path.GetFileName(f.Name) == $"a{motion.From}.tae");
            var copiedTae = TAE.Read(source.Bytes);
            copiedTae.ID += motion.Id - motion.From;
            foreach (var animation in copiedTae.Animations)
            {
                animation.AnimFileName = animation.AnimFileName?.Replace(sourcePrefix, targetPrefix);
                if (animation.MiniHeader is TAE.Animation.AnimMiniHeader.Standard header &&
                    header.ImportsHKX && header.ImportHKXSourceAnimID / 1000000 == motion.From)
                    header.ImportHKXSourceAnimID += difference;
            }
            Add(events, new BinderFile(source.Flags, source.ID + motion.Id - motion.From,
                source.Name.Replace($"a{motion.From}.tae", $"a{motion.Id}.tae"), copiedTae.Write()));
            Write(events, TaeBinder);

            var animations = Read(HkxBinder);
            var clips = animations.Files.Where(f => Path.GetFileName(f.Name).StartsWith(sourcePrefix, StringComparison.Ordinal)).ToArray();
            if (clips.Length == 0)
                throw new HeroBuildException($"No HKX clips for special weapon category {motion.From}");
            foreach (var clip in clips)
                Add(animations, new BinderFile(clip.Flags, checked(clip.ID + difference),
                    clip.Name.Replace(sourcePrefix, targetPrefix), clip.Bytes.ToArray()));
            Write(animations, HkxBinder);

            var behaviors = Read(BehaviorBinder);
            var graph = behaviors.Files.Single(f => f.ID == 7000500);
            string input = Path.Combine(work, "weapon-behavior.hkx");
            string output = Path.Combine(work, "weapon-behavior-patched.hkx");
            string clipList = Path.Combine(work, "weapon-clips.txt");
            File.WriteAllBytes(input, graph.Bytes.ToArray());
            var importedClips = copiedTae.Animations
                .Where(animation => animation.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: true })
                .Select(animation => $"{sourcePrefix}{animation.ID:D6}");
            File.WriteAllLines(clipList, clips.Select(clip => Path.GetFileNameWithoutExtension(clip.Name))
                .Concat(importedClips));
            var start = new ProcessStartInfo("python") { UseShellExecute = false };
            foreach (var argument in new[] { Path.Combine(RepoLayout.FindRoot(), "scripts", "clone_weapon_motion.py"),
                input, output, clipList, sourcePrefix, targetPrefix })
                start.ArgumentList.Add(argument);
            if (graphDonor != null)
            {
                var donorPath = Path.GetFullPath(graphDonor);
                var donor = OodleSupport.RunWithOodle(() => BND4.Read(donorPath));
                var donorGraph = Path.Combine(work, "weapon-graph-donor.hkx");
                File.WriteAllBytes(donorGraph, donor.Files.Single(f => f.ID == graph.ID).Bytes.ToArray());
                start.ArgumentList.Add("--graph-donor");
                start.ArgumentList.Add(donorGraph);
            }
            using var process = Process.Start(start) ?? throw new HeroBuildException("Could not start weapon motion builder");
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new HeroBuildException($"Weapon motion builder failed with exit code {process.ExitCode}");
            graph.Bytes = File.ReadAllBytes(output);
            Write(behaviors, BehaviorBinder);
        }

        static void Add(BND4 binder, BinderFile file)
        {
            if (binder.Files.Any(existing => existing.ID == file.ID || existing.Name == file.Name))
                throw new HeroBuildException($"Weapon motion entry already exists: {file.Name}");
            int next = binder.Files.FindIndex(existing => existing.ID > file.ID);
            binder.Files.Insert(next < 0 ? binder.Files.Count : next, file);
        }
    }
}
