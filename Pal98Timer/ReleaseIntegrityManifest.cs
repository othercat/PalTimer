using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Pal98Timer
{
    internal sealed class ReleaseIntegrityFile
    {
        public string path { get; set; }
        public long size { get; set; }
        public string sha256 { get; set; }
        public string module { get; set; }
        public string normalization { get; set; }
        public string[] enabled_by { get; set; }
    }
    internal sealed class ReleaseIntegritySetting
    {
        public string file { get; set; }
        public string section { get; set; }
        public string key { get; set; }
        public string value { get; set; }
        public string[] allowed_values { get; set; }
        public string default_value { get; set; }
        public long? min_value { get; set; }
        public long? max_value { get; set; }
        public bool ignore_case { get; set; }
    }
    internal sealed class ReleaseIntegrityProfile
    {
        public string content_id { get; set; }
        public string content_version { get; set; }
        public string content_sha256 { get; set; }
        public ReleaseIntegrityFile[] files { get; set; }
        public ReleaseIntegritySetting[] settings { get; set; }
    }
    internal sealed class ReleaseIntegrityGraphics
    {
        public string id { get; set; }
        public ReleaseIntegrityFile[] files { get; set; }
        public string[] absent_files { get; set; }
    }
    internal sealed class ReleaseIntegrityDirectory
    {
        public string path { get; set; }
        public string[] extensions { get; set; }
        public string[] entries { get; set; }
    }
    internal sealed class ReleaseIntegrityFixup
    {
        public int offset { get; set; }
        public string module { get; set; }
        public uint rva { get; set; }
        public string kind { get; set; }
    }
    internal sealed class ReleaseIntegrityRegion
    {
        public string id { get; set; }
        public string module { get; set; }
        public uint? rva { get; set; }
        public uint? pointer_rva { get; set; }
        public string expected { get; set; }
        public ReleaseIntegrityFixup[] fixups { get; set; }
        public int[] protection_states { get; set; }
    }
    internal sealed class ReleaseIntegrityManifest
    {
        internal const string ResourceName = "Pal98Timer.release_integrity.v1.json";
        public string schema { get; set; }
        public string release_id { get; set; }
        public string build { get; set; }
        public string source_commit { get; set; }
        public string source_state { get; set; }
        internal string ManifestSha256 { get; private set; }
        public bool frozen { get; set; }
        public ReleaseIntegrityFile[] files { get; set; }
        public ReleaseIntegrityGraphics[] graphics_chains { get; set; }
        public ReleaseIntegrityProfile[] profiles { get; set; }
        public ReleaseIntegritySetting[] settings { get; set; }
        public ReleaseIntegrityRegion[] memory_regions { get; set; }
        public ReleaseIntegrityDirectory[] exact_directories { get; set; }

        // No external JSON lookup, override, or fallback is permitted here.
        internal static ReleaseIntegrityManifest LoadEmbedded()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
            {
                if (stream == null) throw new InvalidDataException("Missing embedded release manifest");
                using (var reader = new StreamReader(stream)) return Parse(reader.ReadToEnd());
            }
        }
        // Approval is independent of this verification catalog. Every embedded
        // baseline is keyed by bytes, never by a self-reported version string.
        internal static ReleaseIntegrityManifest[] LoadCatalog()
        {
            var assembly = Assembly.GetExecutingAssembly();
            var catalog = assembly.GetManifestResourceNames().Where(n => n == ResourceName ||
                n.StartsWith("Pal98Timer.release_integrity.", StringComparison.Ordinal) && n.EndsWith(".v1.json", StringComparison.Ordinal))
                .Select(n => { using (var stream = assembly.GetManifestResourceStream(n)) using (var reader = new StreamReader(stream)) return Parse(reader.ReadToEnd()); }).ToArray();
            var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var manifest in catalog) {
                var dll = manifest.files.Single(f => f.path.Equals("PAL.dll", StringComparison.OrdinalIgnoreCase));
                if (!identities.Add(dll.size + ":" + dll.sha256)) throw new InvalidDataException("Duplicate DLL build in embedded catalog");
            }
            if (catalog.Length == 0) throw new InvalidDataException("Missing embedded build catalog");
            return catalog;
        }
        internal bool MatchesDll(long size, string hash) => files.Any(f => f.path.Equals("PAL.dll", StringComparison.OrdinalIgnoreCase) && f.size == size && string.Equals(hash, f.sha256, StringComparison.OrdinalIgnoreCase));
        internal static ReleaseIntegrityManifest Parse(string json)
        {
            if (json == null || json.Length > 4 * 1024 * 1024) throw new InvalidDataException("Invalid release manifest size");
            var manifest = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Deserialize<ReleaseIntegrityManifest>(json);
            if (manifest == null || manifest.schema != "PAL98.ReleaseIntegrity.v1" || string.IsNullOrWhiteSpace(manifest.release_id) ||
                manifest.release_id.Length > 128 || manifest.files == null || manifest.profiles == null || manifest.graphics_chains == null ||
                manifest.memory_regions == null || manifest.settings == null || manifest.memory_regions.Length > 128 ||
                manifest.profiles.Length > 128 || manifest.graphics_chains.Length > 16) throw new InvalidDataException("Invalid release manifest");
            if (manifest.frozen && (string.IsNullOrWhiteSpace(manifest.build) || manifest.files.Length == 0 || manifest.profiles.Length == 0 ||
                manifest.graphics_chains.Length == 0 || manifest.memory_regions.Length == 0)) throw new InvalidDataException("Incomplete frozen manifest");
            ValidateFiles(manifest.files); ValidateSettings(manifest.settings);
            foreach (var file in manifest.files.Where(f => f.enabled_by != null))
                if (file.enabled_by.Any(path => !manifest.files.Any(m => m.path == path && m.normalization == "copymen-enabled-v1")))
                    throw new InvalidDataException("Unknown enabling module");
            var directories = manifest.exact_directories ?? new ReleaseIntegrityDirectory[0];
            if (directories.Length > 1) throw new InvalidDataException("Only the Copymen script directory can be enumerated");
            foreach (var directory in directories)
            {
                if (directory == null || directory.path != "copymen_scripts" || directory.extensions == null || directory.extensions.Length != 3 ||
                    !new HashSet<string>(directory.extensions, StringComparer.OrdinalIgnoreCase).SetEquals(new[] { ".json", ".txt", ".rule" }) ||
                    directory.entries == null || directory.entries.Length > 256 ||
                    directory.entries.Any(p => !SafePath(p) || p.Length > 128 || p.IndexOf('/') >= 0 || p.TrimEnd(' ', '.') != p ||
                        Regex.IsMatch(p, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase) ||
                        !directory.extensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase)) ||
                    directory.entries.Distinct(StringComparer.OrdinalIgnoreCase).Count() != directory.entries.Length)
                    throw new InvalidDataException("Invalid exact Copymen directory contract");
            }
            var profiles = new HashSet<string>(StringComparer.Ordinal);
            foreach (var profile in manifest.profiles)
            {
                if (profile == null || string.IsNullOrEmpty(profile.content_id) || profile.content_version == null || !Hash(profile.content_sha256) ||
                    !profiles.Add(profile.content_id + "\n" + profile.content_version + "\n" + profile.content_sha256)) throw new InvalidDataException("Invalid release profile");
                ValidateFiles(profile.files); ValidateSettings(profile.settings ?? new ReleaseIntegritySetting[0]);
            }
            var graphics = new HashSet<string>(StringComparer.Ordinal);
            foreach (var chain in manifest.graphics_chains)
            {
                if (chain == null || string.IsNullOrEmpty(chain.id) || !graphics.Add(chain.id) || chain.files == null || chain.files.Length == 0)
                    throw new InvalidDataException("Invalid graphics chain");
                ValidateFiles(chain.files);
                if (chain.absent_files != null && chain.absent_files.Any(p => !SafePath(p))) throw new InvalidDataException("Invalid absent file");
            }
            var regions = new HashSet<string>(StringComparer.Ordinal);
            foreach (var region in manifest.memory_regions)
            {
                if (region == null || string.IsNullOrEmpty(region.id) || !regions.Add(region.id) || !ModuleName(region.module) ||
                    region.rva.HasValue == region.pointer_rva.HasValue ||
                    region.expected == null || !Regex.IsMatch(region.expected, "^(?:[0-9a-fA-F]{2}){1,4096}$") ||
                    region.protection_states != null && (region.protection_states.Length == 0 || region.protection_states.Any(v => v < 0 || v > 4)))
                    throw new InvalidDataException("Invalid memory region");
                if ((region.rva.HasValue ? (ulong)region.rva.Value + (uint)(region.expected.Length / 2) : (ulong)region.pointer_rva.Value + 4) > 0x100000000UL)
                    throw new InvalidDataException("Memory region overflows 32-bit module range");
                var occupied = new HashSet<int>();
                foreach (var fixup in region.fixups ?? new ReleaseIntegrityFixup[0])
                    if (fixup == null || !ModuleName(fixup.module) || (fixup.kind != "abs32" && fixup.kind != "rel32") ||
                        fixup.offset < 0 || (long)fixup.offset + 4 > region.expected.Length / 2 ||
                        Enumerable.Range(fixup.offset, 4).Any(i => !occupied.Add(i))) throw new InvalidDataException("Invalid memory fixup");
            }
            using (var sha = SHA256.Create()) manifest.ManifestSha256 = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-", "").ToLowerInvariant();
            return manifest;
        }
        private static void ValidateFiles(ReleaseIntegrityFile[] files)
        {
            if (files == null || files.Length > 4096) throw new InvalidDataException("Invalid release files");
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
                if (file == null || !SafePath(file.path) || !paths.Add(file.path) || file.size < 0 || !Hash(file.sha256) ||
                    file.module != null && !ModuleName(file.module) ||
                    file.normalization != null && (file.normalization != "copymen-enabled-v1" ||
                        !file.path.StartsWith("copymen_scripts/", StringComparison.Ordinal) || !file.path.EndsWith(".module.json", StringComparison.Ordinal) || file.size > 65536) ||
                    file.enabled_by != null && (file.normalization != null || file.enabled_by.Length == 0 || file.enabled_by.Length > 256 ||
                        file.enabled_by.Any(p => !SafePath(p)) || file.enabled_by.Distinct(StringComparer.Ordinal).Count() != file.enabled_by.Length))
                    throw new InvalidDataException("Invalid release file");
        }
        private static void ValidateSettings(ReleaseIntegritySetting[] settings)
        {
            if (settings == null || settings.Length > 4096) throw new InvalidDataException("Invalid release settings");
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var setting in settings)
                if (setting == null || !SafePath(setting.file) || string.IsNullOrWhiteSpace(setting.section) || string.IsNullOrWhiteSpace(setting.key) ||
                    (setting.value != null ? 1 : 0) + (setting.allowed_values != null ? 1 : 0) + (setting.min_value.HasValue || setting.max_value.HasValue ? 1 : 0) != 1 ||
                    (setting.min_value.HasValue || setting.max_value.HasValue) && (!setting.min_value.HasValue || !setting.max_value.HasValue || setting.min_value > setting.max_value) ||
                    setting.ignore_case && setting.allowed_values == null ||
                    setting.allowed_values != null && (setting.allowed_values.Length == 0 || setting.allowed_values.Length > 64 ||
                        setting.allowed_values.Any(v => v == null) || setting.allowed_values.Select(ReleaseIntegrityVerifier.Normalize).Distinct(setting.ignore_case ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).Count() != setting.allowed_values.Length) ||
                    !keys.Add(setting.file + "\n" + setting.section + "\n" + setting.key)) throw new InvalidDataException("Invalid release setting");
        }
        internal static bool Hash(string text) { return text != null && Regex.IsMatch(text, "^[0-9a-fA-F]{64}$"); }
        // Only the owner's explicitly approved identities. Adding a
        // supported candidate baseline never promotes that DLL to official.
        internal string OfficialPalDllVersion(long size, string hash)
        { return ApprovedPalDllVersion(size, hash); }
        internal static string ApprovedPalDllVersion(long size, string hash)
        {
            // Original r18. Local file identity is independent of server approval.
            if (size == 2250752 && string.Equals(hash, "e959f017f27454f11f9767d7966c5f699751ed03f1d37a1e7ff4fbd49266d6ac", StringComparison.OrdinalIgnoreCase)) return "1.7.7.3";
            // Original r17. Local file identity is independent of server approval.
            if (size == 2245120 && string.Equals(hash, "67a22122bbf8304bfc48098f22b457b1597aebd251d48afeb67a667b90e7c561", StringComparison.OrdinalIgnoreCase)) return "1.7.7.2";
            // Original r16. Local file identity is independent of server approval.
            if (size == 2237440 && string.Equals(hash, "e620228a002ec38ede02d0d757d37571851e3ce09d42ce70abe07bac5f6741f2", StringComparison.OrdinalIgnoreCase)) return "1.7.7.1";
            // Original r15. Local file identity is independent of server approval.
            if (size == 2236416 && string.Equals(hash, "c6a094b92d3fcb7e395396c5335be2fe2c64a7a08870cabc549e4198f97642fb", StringComparison.OrdinalIgnoreCase)) return "1.7.7.0";
            // Original r14. Local file identity is independent of server approval.
            if (size == 2235904 && string.Equals(hash, "09624f936f3ba51fb7540ddf75f132727248b8500a8e37569c04a2b302423c9c", StringComparison.OrdinalIgnoreCase)) return "1.7.6.3";
            // Original r13. Local file identity is independent of server approval.
            if (size == 2235392 && string.Equals(hash, "009ba46ee603dd33600c505482c33bd48e25f514d1ab129e8fbe5f2c8876e253", StringComparison.OrdinalIgnoreCase)) return "1.7.6.2";
            // Original r12. Local file identity is independent of server approval.
            if (size == 2233344 && string.Equals(hash, "b679991d9289eb36d913ff5439f5617ff49ad9d1d7cc621faa72d54eaf9692fd", StringComparison.OrdinalIgnoreCase)) return "1.7.6.1";
            // Original r11. Local file identity is independent of server approval.
            if (size == 2231808 && string.Equals(hash, "46779957a3b2056632d9b80b8322f7ecda70476ec0f6f71e96c41e2fedcba6a0", StringComparison.OrdinalIgnoreCase)) return "1.7.6.0";
            // Original r10. Local file identity is independent of server approval.
            if (size == 2228224 && string.Equals(hash, "3b0f009c01c5764d76602de4ace8aa91369ee2b757d42e5379aa246faf4cf332", StringComparison.OrdinalIgnoreCase)) return "1.7.5.0";
            // Original r8 and r9.
            if (size == 2214912 && string.Equals(hash, "fef9a7e740b0212257d64a7438569d3dc5038a87b6db3ae65481929ea15df4e0", StringComparison.OrdinalIgnoreCase)) return "1.7.3.1";
            if (size == 2216960 && string.Equals(hash, "d4dc0ac3d6995574b973a80bc72d90b83edd01ee61159e1c4621f64e0d063b2b", StringComparison.OrdinalIgnoreCase)) return "1.7.2.9";
            // Owner-requested r6 official DLL identity; verification and gameplay acceptance stay separate.
            if (size == 2204672 && string.Equals(hash, "3de90ab2565ea49dc0c15a03c1cacd0904b8c4b26f36a6da101b110a7f0993c0", StringComparison.OrdinalIgnoreCase)) return "1.7.2.6";
            // Original v1.72 maintenance release; bind exact bytes independently of display version.
            if (size == 2206208 && string.Equals(hash, "54b4fbf397c22a4eb7910f6719fbae1c8331bd586aa819b20183ca991e8c30f8", StringComparison.OrdinalIgnoreCase)) return "1.7.2.3";
            // Original v1.72 maintenance release; bind exact bytes independently of display version.
            if (size == 2206208 && string.Equals(hash, "4ad3fe1853546f72c4eb46512b0e9f1aae6b275b8d0ddf9b0dfdf606b9270748", StringComparison.OrdinalIgnoreCase)) return "1.7.2.4";
            // Original v1.72 maintenance release; bind exact bytes independently of display version.
            if (size == 2204672 && string.Equals(hash, "42e5ac90f1b39a5f55d33647e1ad1f03091454f02ad1304f4dfbf2d201ac2e50", StringComparison.OrdinalIgnoreCase)) return "1.7.2.5";
            // Same-version relay/content recognition update; exact local build only.
            if (size == 2236416 && string.Equals(hash, "2ce7c6817456bf1b5ad6dc5114bcbffb38cc1f9bc16ecd8e70140be65f371c1a", StringComparison.OrdinalIgnoreCase)) return "1.7.2.2";
            // Owner-requested v1.72 / 1.7.2.2 Wine God and relay release.
            if (size == 2233856 && string.Equals(hash, "ac725edce8c2a0c817ffb4029c8eb9ecb4b0ff41220818aa2a1d4cae06b7cf75", StringComparison.OrdinalIgnoreCase)) return "1.7.2.2";
            // General v1.72 package: owner-designated 2026-10-13 display revision.
            if (size == 2233344 && string.Equals(hash, "01d8b88fef06232b857be88aba9de6d8d00577d3496fb3032381de4a55a20afa", StringComparison.OrdinalIgnoreCase)) return "1.7.2.1";
            if (size == 2233344 && string.Equals(hash, "e882561826fe5e44db113739a91cef67654f9f27e0fda5cc2e2919158a1b8f0d", StringComparison.OrdinalIgnoreCase)) return "1.7.2.1";
            if (size == 2206208 && string.Equals(hash, "b67309544504a1a7223eff1324d8ac42b2ed8bc4e9b3663d645b05eb20d3a95f", StringComparison.OrdinalIgnoreCase)) return "1.7.3.0";
            if (size == 2183168 && string.Equals(hash, "58cb4b5b25ebcc230488dfa9e0aec37121bcdfed69e147039128f8a1b2ed5f39", StringComparison.OrdinalIgnoreCase)) return "1.7.2.0";
            // v1.71 native repair: Anu dying dialogue in the scripted automatic Stone Elder battle.
            if (size == 2156032 && string.Equals(hash, "a15d3a922103ea8a4154106d93f1f73414ab8a869277943b0925968025899b48", StringComparison.OrdinalIgnoreCase)) return "1.7.1.2";
            // v1.71 display revision: clean hardcore status and local device suffix.
            if (size == 2153472 && string.Equals(hash, "5dd696bc4fe887cbbfac037a63b91d0e2d0767a81ede590e3b792b9947912f8f", StringComparison.OrdinalIgnoreCase)) return "1.7.1.1";
            // Owner-approved v1.71 hardcore display / local speed and default numpad Enter fix.
            if (size == 2149376 && string.Equals(hash, "468eb5f8a2686cdcc6fce519819536806937faa69718603ce99834d183d4d6fb", StringComparison.OrdinalIgnoreCase)) return "1.7.1.0";
            // Owner-approved v1.70 release; the embedded baseline is bound to this exact DLL/MAP build.
            if (size == 2144256 && string.Equals(hash, "159fe8a10cbcbf7f544e8daeb2ca544adabe03f52f46028d3ba5b1efa86bb703", StringComparison.OrdinalIgnoreCase)) return "1.7.0.0";
            if (size == 2016256 && string.Equals(hash, "b16a613b73d1d7ddd6cad12ddef5262c123908f50ba2fa3dcbaed51dd0708700", StringComparison.OrdinalIgnoreCase)) return "1.6.8.10";
            // Explicitly approved together with 20260925 for the 3.37.7 test package.
            if (size == 2064384 && string.Equals(hash, "064a85def9ebe62652cc89b228413a9f1055335961016f1f927f2748cd9a440e", StringComparison.OrdinalIgnoreCase)) return "1.6.8.12";
            // Owner approved this exact restart-fix build after VM restart testing.
            if (size == 2105856 && string.Equals(hash, "dafcd51e09866016e565f9cfe6c10497e3f8c9680d489d692e1c0c0c35dd8304", StringComparison.OrdinalIgnoreCase)) return "1.6.8.16";
            // Integrated dev build: recording is absent unless debug.ini explicitly opts in.
            if (size == 2144256 && string.Equals(hash, "06e10f2be0d610f7dcadac8bd0eb146a155409d9bb53d6ef290d8460b58152d1", StringComparison.OrdinalIgnoreCase)) return "1.6.8.17";
            if (size == 526336 && string.Equals(hash, "b3bc8a7b53cb92a8e7910c3b6e3176cdfeb888ca50cba79c8e26c4f8e9b634e6", StringComparison.OrdinalIgnoreCase)) return "1.14";
            if (size == 477184 && string.Equals(hash, "cb47b9e66119de098c3d4d9bc6a1fe2d9c0672d1afc2a13d8110f3a98a8ac8b0", StringComparison.OrdinalIgnoreCase)) return "1.02";
            return null;
        }
        internal static bool SafePath(string path)
        {
            return !string.IsNullOrEmpty(path) && path.Length < 1024 && !Path.IsPathRooted(path) && path.IndexOfAny(new[] { ':', '\\', '\0', '\r', '\n' }) < 0 &&
                path.Split('/').All(p => p.Length != 0 && p != "." && p != ".." && p.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
        }
        private static bool ModuleName(string name) { return SafePath(name) && name.IndexOf('/') < 0; }
        internal ReleaseIntegrityProfile FindProfile(RuntimeTimingMode mode)
        {
            return mode == null ? null : profiles.SingleOrDefault(p => p.content_id == mode.ContentId && p.content_version == mode.ContentVersion &&
                string.Equals(p.content_sha256, mode.ContentHash, StringComparison.OrdinalIgnoreCase));
        }
    }
}
