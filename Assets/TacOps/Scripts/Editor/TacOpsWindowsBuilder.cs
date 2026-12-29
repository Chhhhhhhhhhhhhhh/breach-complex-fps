using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using TacOps.Contracts;

namespace TacOps.Editor
{
    /// <summary>
    /// Headless Windows x64 full rebuild &amp; standalone player build driver for Iron Killhouse.
    /// Rebuilds all 3 tactical arenas (Killhouse_Main, BreachHouse, HarborDepot), re-wires the 8-gun arsenal,
    /// audio, and UI sprites, bakes GPU progressive GI + LightProbes + ReflectionProbes + Contact Shadows,
    /// runs deterministic PC texture compression, re-bakes minimap floorplans &amp; shader safety,
    /// pre-bakes 100% of CJK glyphs &amp; UI patches, enforces shipping PlayerSettings + app icon,
    /// compiles a clean Build_TacOps/IronKillhouse.exe, strips dev/unused runtime bloat, and bundles docs.
    /// </summary>
    public static class TacOpsWindowsBuilder
    {
        public const string OutputDirectory = "Build_TacOps";
        public const string OutputExeName = "IronKillhouse.exe";
        public const string AppIconAssetPath = "Assets/TacOps/UI/AppIcon_IronKillhouse.png";

        public const string ReleaseProductName = "Iron Killhouse Encore";
        public const string ReleaseCompanyName = "IronKillhouse Studio";
        public const string ReleaseBundleVersion = "2.3.4";
        public const string ReleaseAppIdentifier = "com.ironkillhousestudio.ironkillhouse.encore";

        private const string ReleaseReadmeSourcePath = "docs/RELEASE_README.md";
        private const string LicenseSourcePath = "LICENSE";
        private const string ThirdPartySourcePath = "THIRD_PARTY_ASSETS.md";

        internal static readonly string[] CanonicalSceneOrder = Array.ConvertAll(
            TacOpsMapCatalog.AllMaps, map => "Assets/TacOps/Scenes/" + map.SceneName + ".unity");

        [MenuItem("TacOps/Build/Rebuild All 3 Scenes & Build Windows x64 Player")]
        public static void RebuildAllAndBuildWindows()
        {
            Debug.Log("[TacOpsWindowsBuilder] === Step 1/10: Building Killhouse_Main ===");
            TacOpsSceneBuilder.BuildAll();

            Debug.Log("[TacOpsWindowsBuilder] === Step 2/10: Building BreachHouse ===");
            TacOpsBreachHouseBuilder.BuildAll();

            Debug.Log("[TacOpsWindowsBuilder] === Step 3/10: Building HarborDepot ===");
            TacOpsHarborDepotBuilder.BuildAll();

            Debug.Log("[TacOpsWindowsBuilder] === Step 4/10: Wiring 8-Gun Arsenal, Audio & UI Sprites ===");
            TacOpsWeaponArsenalWiring.WireArsenalAllScenes();
            TacOpsAudioArsenalBinder.BindAllArsenalAudio();
            TacOpsUiSpriteBinderV13.BindAllUiSprites();

            Debug.Log("[TacOpsWindowsBuilder] === Step 5/10: Baking GPU GI Lighting, Probes & Contact Shadows ===");
            TacOpsLightingOverhaulV14.BakeAllThreeScenes();

            Debug.Log("[TacOpsWindowsBuilder] === Step 6/10: Optimizing PC Texture Importers (resS Compression) ===");
            TacOpsBuildOptimizerV13.OptimizeTextureImporters();

            Debug.Log("[TacOpsWindowsBuilder] === Step 7/10: Baking Minimap Floorplans & Shader Safety ===");
            TacOpsBuildOptimizerV13.BakeMinimapFloorplans();
            TacOpsBuildOptimizerV13.EnsureScopeDofProfileAndShaderSafety();

            Debug.Log("[TacOpsWindowsBuilder] === Step 8/10: Patching UI & Pre-Baking 100% CJK Glyphs ===");
            TacOpsPhase19UiPatcherV15.PatchAllThreeScenes();

            Debug.Log("[TacOpsWindowsBuilder] === Step 9/10: Enforcing Shipping PlayerSettings, Icon & Scene Order ===");
            EnsureProductionPlayerSettings();
            HarborDepotMaterialLibrary.RegisterAllBuildSettingsScenes(TacOpsHarborDepotBuilder.ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log("[TacOpsWindowsBuilder] === Step 10/10: Building Clean Windows x64 Standalone Player ===");
            BuildWindowsOnly();
        }

        [MenuItem("TacOps/Build/Rebuild BreachHouse & Build Windows x64 Player")]
        public static void RebuildBreachHouseAndBuildWindows()
        {
            Debug.Log("[TacOpsWindowsBuilder] === Fast Step 1/8: Rebuilding BreachHouse ===");
            TacOpsBreachHouseBuilder.BuildAll();

            Debug.Log("[TacOpsWindowsBuilder] === Fast Step 2/8: Wiring 8-Gun Arsenal, Audio & UI Sprites ===");
            TacOpsWeaponArsenalWiring.WireArsenalAllScenes();
            TacOpsAudioArsenalBinder.BindAllArsenalAudio();
            TacOpsUiSpriteBinderV13.BindAllUiSprites();

            Debug.Log("[TacOpsWindowsBuilder] === Fast Step 3/8: Updating URP Assets & Baking BreachHouse GI ===");
            TacOpsLightingOverhaulV14.PrepareLightingAssets();
            TacOpsLightingOverhaulV14.BakeBreachHouse();

            Debug.Log("[TacOpsWindowsBuilder] === Fast Step 4/8: Optimizing PC Texture Importers (resS Compression) ===");
            TacOpsBuildOptimizerV13.OptimizeTextureImporters();

            Debug.Log("[TacOpsWindowsBuilder] === Fast Step 5/8: Baking Minimap Floorplans & Shader Safety ===");
            TacOpsBuildOptimizerV13.BakeMinimapFloorplans();
            TacOpsBuildOptimizerV13.EnsureScopeDofProfileAndShaderSafety();

            Debug.Log("[TacOpsWindowsBuilder] === Fast Step 6/8: Patching UI & Pre-Baking 100% CJK Glyphs ===");
            TacOpsPhase19UiPatcherV15.PatchAllThreeScenes();

            Debug.Log("[TacOpsWindowsBuilder] === Fast Step 7/8: Enforcing Shipping PlayerSettings, Icon & Scene Order ===");
            EnsureProductionPlayerSettings();
            HarborDepotMaterialLibrary.RegisterAllBuildSettingsScenes(TacOpsHarborDepotBuilder.ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log("[TacOpsWindowsBuilder] === Fast Step 8/8: Building Clean Windows x64 Standalone Player ===");
            BuildWindowsOnly();
        }

        [MenuItem("TacOps/Build/Enforce Shipping PlayerSettings & App Icon")]
        public static void EnsureProductionPlayerSettings()
        {
            TacOpsViewmodelAnimControllerBuilder.EnsureAllViewmodelMeshesReadable();

            PlayerSettings.companyName = ReleaseCompanyName;
            PlayerSettings.productName = ReleaseProductName;
            PlayerSettings.bundleVersion = ReleaseBundleVersion;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, ReleaseAppIdentifier);
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.0627451f, 0.078431375f, 0.101960786f, 1f);

            // Ensure crisp uncompressed RGBA32 import on our 512x512 tactical emblem
            TextureImporter iconImporter = AssetImporter.GetAtPath(AppIconAssetPath) as TextureImporter;
            if (iconImporter != null)
            {
                bool dirty = false;
                if (iconImporter.textureType != TextureImporterType.Default) { iconImporter.textureType = TextureImporterType.Default; dirty = true; }
                if (iconImporter.mipmapEnabled) { iconImporter.mipmapEnabled = false; dirty = true; }
                if (!iconImporter.alphaIsTransparency) { iconImporter.alphaIsTransparency = true; dirty = true; }
                if (iconImporter.maxTextureSize != 512) { iconImporter.maxTextureSize = 512; dirty = true; }
                if (iconImporter.textureCompression != TextureImporterCompression.Uncompressed) { iconImporter.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (iconImporter.npotScale != TextureImporterNPOTScale.None) { iconImporter.npotScale = TextureImporterNPOTScale.None; dirty = true; }

                TextureImporterPlatformSettings pcIconSettings = iconImporter.GetPlatformTextureSettings("Standalone");
                if (!pcIconSettings.overridden
                    || pcIconSettings.maxTextureSize != 512
                    || pcIconSettings.format != TextureImporterFormat.RGBA32
                    || pcIconSettings.textureCompression != TextureImporterCompression.Uncompressed
                    || pcIconSettings.crunchedCompression)
                {
                    pcIconSettings.name = "Standalone";
                    pcIconSettings.overridden = true;
                    pcIconSettings.maxTextureSize = 512;
                    pcIconSettings.format = TextureImporterFormat.RGBA32;
                    pcIconSettings.textureCompression = TextureImporterCompression.Uncompressed;
                    pcIconSettings.crunchedCompression = false;
                    pcIconSettings.compressionQuality = 100;
                    iconImporter.SetPlatformTextureSettings(pcIconSettings);
                    dirty = true;
                }

                if (dirty)
                {
                    iconImporter.SaveAndReimport();
                }
            }

            Texture2D iconTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconAssetPath);
            if (iconTex != null)
            {
                int[] defaultSizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Unknown, IconKind.Any);
                int defaultCount = (defaultSizes != null && defaultSizes.Length > 0) ? defaultSizes.Length : 1;
                var defaultIcons = new Texture2D[defaultCount];
                for (int i = 0; i < defaultCount; i++)
                {
                    defaultIcons[i] = iconTex;
                }
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, defaultIcons, IconKind.Any);

                int[] standaloneSizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Any);
                if (standaloneSizes != null && standaloneSizes.Length > 0)
                {
                    var standaloneIcons = new Texture2D[standaloneSizes.Length];
                    for (int i = 0; i < standaloneSizes.Length; i++)
                    {
                        standaloneIcons[i] = iconTex;
                    }
                    PlayerSettings.SetIcons(NamedBuildTarget.Standalone, standaloneIcons, IconKind.Any);
                }

                Debug.Log(
                    $"[TacOpsWindowsBuilder] Shipping PlayerSettings enforced: '{ReleaseProductName}' v{ReleaseBundleVersion} " +
                    $"by '{ReleaseCompanyName}', AppIcon='{AppIconAssetPath}' ({iconTex.width}x{iconTex.height}, " +
                    $"defaultSlots={defaultCount}, standaloneSlots={(standaloneSizes != null ? standaloneSizes.Length : 0)}).");
            }
            else
            {
                Debug.LogWarning($"[TacOpsWindowsBuilder] App icon not found at '{AppIconAssetPath}'; skipping icon assignment.");
            }
        }

        [MenuItem("TacOps/Build/Build Windows x64 Player Only")]
        public static void BuildWindowsOnly()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            // A local validation build can be checked before replacing a playable installation.
            string outDir = Array.IndexOf(Environment.GetCommandLineArgs(), "-stageEncore") >= 0
                ? Path.Combine(projectRoot, "Build_EncoreStaging")
                : Path.Combine(projectRoot, OutputDirectory);

            foreach (string path in CanonicalSceneOrder)
                if (!File.Exists(Path.Combine(projectRoot, path)))
                    throw new BuildFailedException("Missing map " + path);

            EnsureProductionPlayerSettings();
            HarborDepotMaterialLibrary.RegisterAllBuildSettingsScenes(TacOpsHarborDepotBuilder.ScenePath);
            AssetDatabase.SaveAssets();

            TacticalViewmodelBuilder.EnsureLinearWeaponMasks();

            // 1. Clean stale files/directories before building (prevents dirty in-place overwrites)
            CleanOutputDirectory(outDir);

            string exePath = Path.Combine(outDir, OutputExeName);
            var options = new BuildPlayerOptions
            {
                scenes = CanonicalSceneOrder,
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            // Player serialization can report success even when a shader
            // variant failed. Never publish a magenta material as a clean build.
            int diagnosticErrors = 0;
            foreach (var step in report.steps)
            {
                foreach (var message in step.messages)
                {
                    bool error = message.type == LogType.Error || message.type == LogType.Exception ||
                                 message.type == LogType.Assert;
                    if (error) diagnosticErrors++;
                    if (error || message.type == LogType.Warning)
                        Debug.Log($"[Encore] Build diagnostic ({message.type} at {step.name}): {message.content}");
                }
            }

            if (summary.result != BuildResult.Succeeded || summary.totalErrors > 0 || diagnosticErrors > 0)
            {
                string msg = $"[TacOpsWindowsBuilder] Windows x64 build FAILED: result={summary.result}, errors={summary.totalErrors}, step errors={diagnosticErrors}, warnings={summary.totalWarnings}";
                Debug.LogError(msg);
                throw new InvalidOperationException(msg);
            }

            // 2. Post-build cleanup (strip DoNotShip folders & unused D3D12/DirectStorage runtime bloat) + bundle docs
            RunPostBuildCleanupAndPackaging(projectRoot, outDir, summary);
        }

        private static void CleanOutputDirectory(string outDir)
        {
            if (Directory.Exists(outDir))
            {
                try
                {
                    string[] entries = Directory.GetFileSystemEntries(outDir);
                    for (int i = 0; i < entries.Length; i++)
                    {
                        string entry = entries[i];
                        if (Directory.Exists(entry))
                        {
                            Directory.Delete(entry, recursive: true);
                        }
                        else if (File.Exists(entry))
                        {
                            File.SetAttributes(entry, FileAttributes.Normal);
                            File.Delete(entry);
                        }
                    }

                    Debug.Log($"[TacOpsWindowsBuilder] Cleaned stale output directory before build ({entries.Length} entries removed): {outDir}");
                }
                catch (Exception ex)
                {
                    string err =
                        $"[TacOpsWindowsBuilder] Failed to clean output directory '{outDir}' before build " +
                        $"(close any running '{OutputExeName}' process and retry): {ex.Message}";
                    Debug.LogError(err);
                    throw new IOException(err, ex);
                }
            }
            else
            {
                Directory.CreateDirectory(outDir);
            }
        }

        private static void RunPostBuildCleanupAndPackaging(string projectRoot, string outDir, BuildSummary summary)
        {
            long strippedBytes = 0;
            var strippedItems = new StringBuilder(256);

            // A. Remove Unity DoNotShip backup & Burst debug directories
            string[] subDirs = Directory.GetDirectories(outDir);
            for (int i = 0; i < subDirs.Length; i++)
            {
                string dirPath = subDirs[i];
                string dirName = Path.GetFileName(dirPath);
                if (dirName.EndsWith("_BackUpThisFolder_ButDontShipItWithYourGame", StringComparison.OrdinalIgnoreCase)
                    || dirName.EndsWith("_BurstDebugInformation_DoNotShip", StringComparison.OrdinalIgnoreCase))
                {
                    long bytes = ComputeDirectorySize(dirPath);
                    Directory.Delete(dirPath, recursive: true);
                    strippedBytes += bytes;
                    AppendLogToken(strippedItems, $"{dirName}/ ({bytes / (1024f * 1024f):0.00} MB)");
                }
            }

            // B. When strictly targeting D3D11 (no Direct3D12 in PlayerSettings), strip unused D3D12/ Agility SDK
            //    and unused DirectStorage payloads — guarded by live PE import-table inspection of UnityPlayer.dll
            //    so we NEVER remove a statically imported DLL (preventing 0xC0000135 loader failures).
            bool strictlyD3D11 = IsStrictlyDirect3D11WindowsBuild();
            if (strictlyD3D11)
            {
                string d3d12Dir = Path.Combine(outDir, "D3D12");
                if (Directory.Exists(d3d12Dir))
                {
                    long bytes = ComputeDirectorySize(d3d12Dir);
                    Directory.Delete(d3d12Dir, recursive: true);
                    strippedBytes += bytes;
                    AppendLogToken(strippedItems, $"D3D12/ ({bytes / (1024f * 1024f):0.00} MB)");
                }

                string unityPlayerDll = Path.Combine(outDir, "UnityPlayer.dll");
                string[] dstorageCandidates = { "dstoragecore.dll", "dstorage.dll" };
                for (int i = 0; i < dstorageCandidates.Length; i++)
                {
                    string dllName = dstorageCandidates[i];
                    string dllPath = Path.Combine(outDir, dllName);
                    if (!File.Exists(dllPath))
                    {
                        continue;
                    }

                    if (PeStaticImportsContains(unityPlayerDll, dllName))
                    {
                        Debug.Log(
                            $"[TacOpsWindowsBuilder] Keeping '{dllName}' ({new FileInfo(dllPath).Length / 1024f:0.0} KB): " +
                            "statically imported by UnityPlayer.dll PE header (required by Windows loader).");
                        continue;
                    }

                    long bytes = new FileInfo(dllPath).Length;
                    File.Delete(dllPath);
                    strippedBytes += bytes;
                    AppendLogToken(strippedItems, $"{dllName} ({bytes / (1024f * 1024f):0.00} MB)");
                }
            }

            // B2. Stamp real Windows PE VS_VERSION_INFO metadata onto IronKillhouse.exe
            //     (Unity's precompiled WindowsPlayer stub ships with blank ProductName/CompanyName/FileDescription).
            string builtExePath = Path.Combine(outDir, OutputExeName);
            bool versionStamped = StampExecutableVersionInfo(builtExePath);
            if (!versionStamped) throw new BuildFailedException("The updater requires a versioned Windows player.");
            BuildUpdater(projectRoot, outDir);

            // C. Bundle clean shipping documentation alongside IronKillhouse.exe
            int docsCopied = 0;
            docsCopied += CopyShippingDoc(Path.Combine(projectRoot, ReleaseReadmeSourcePath), Path.Combine(outDir, "README.txt"), normalizeCrlf: true) ? 1 : 0;
            docsCopied += CopyShippingDoc(Path.Combine(projectRoot, "docs/Encore.zh-CN.txt"), Path.Combine(outDir, "新版说明.txt"), normalizeCrlf: true) ? 1 : 0;
            docsCopied += CopyShippingDoc(Path.Combine(projectRoot, LicenseSourcePath), Path.Combine(outDir, "LICENSE.txt"), normalizeCrlf: true) ? 1 : 0;
            // Keep both filenames so an in-place upgrade replaces the previous split licenses.
            docsCopied += CopyShippingDoc(Path.Combine(projectRoot, LicenseSourcePath), Path.Combine(outDir, "LICENSE-CODE.txt"), normalizeCrlf: true) ? 1 : 0;
            docsCopied += CopyShippingDoc(Path.Combine(projectRoot, LicenseSourcePath), Path.Combine(outDir, "LICENSE-ASSETS.txt"), normalizeCrlf: true) ? 1 : 0;
            docsCopied += CopyShippingDoc(Path.Combine(projectRoot, ThirdPartySourcePath), Path.Combine(outDir, "THIRD_PARTY_ASSETS.md"), normalizeCrlf: true) ? 1 : 0;

            // D. Compute final shipping footprint & sharedassets0.assets.resS audit
            long finalDirBytes = ComputeDirectorySize(outDir);
            int finalFileCount = Directory.GetFiles(outDir, "*", SearchOption.AllDirectories).Length;
            string resSPath = Path.Combine(outDir, Path.GetFileNameWithoutExtension(OutputExeName) + "_Data", "sharedassets0.assets.resS");
            string resSInfo = File.Exists(resSPath)
                ? $"{new FileInfo(resSPath).Length / (1024f * 1024f):0.00} MB"
                : "n/a";

            Debug.Log(
                $"[TacOpsWindowsBuilder] SUCCESS: {Path.Combine(outDir, OutputExeName)} " +
                $"(ShippingTotal={finalDirBytes / (1024f * 1024f):0.00} MB across {finalFileCount} files, " +
                $"sharedassets0.assets.resS={resSInfo}, UnityRaw={summary.totalSize / (1024f * 1024f):0.0} MB, " +
                $"Stripped={strippedBytes / (1024f * 1024f):0.00} MB [{(strippedItems.Length > 0 ? strippedItems.ToString() : "none")}], " +
                $"DocsBundled={docsCopied}, PeVersionStamped={versionStamped}, StrictlyD3D11={strictlyD3D11}, Time={summary.totalTime.TotalSeconds:0.1}s, Warnings={summary.totalWarnings})");
        }

        private static bool IsStrictlyDirect3D11WindowsBuild()
        {
            if (PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64))
            {
                return false;
            }

            GraphicsDeviceType[] apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64);
            if (apis == null || apis.Length == 0)
            {
                return false;
            }

            bool hasD3D11 = false;
            for (int i = 0; i < apis.Length; i++)
            {
                if (apis[i] == GraphicsDeviceType.Direct3D12)
                {
                    return false;
                }
                if (apis[i] == GraphicsDeviceType.Direct3D11)
                {
                    hasD3D11 = true;
                }
            }

            return hasD3D11;
        }

        /// <summary>
        /// Parses a PE32/PE32+ binary's IMAGE_DIRECTORY_ENTRY_IMPORT table to check whether
        /// the Windows OS loader statically requires a given DLL name at process startup.
        /// Returns true conservatively if the file cannot be read or parsed.
        /// </summary>
        private static bool PeStaticImportsContains(string peFilePath, string targetDllName)
        {
            if (string.IsNullOrEmpty(peFilePath) || !File.Exists(peFilePath) || string.IsNullOrEmpty(targetDllName))
            {
                return true;
            }

            try
            {
                byte[] data = File.ReadAllBytes(peFilePath);
                if (data.Length < 0x100 || data[0] != (byte)'M' || data[1] != (byte)'Z')
                {
                    return true;
                }

                int peOffset = BitConverter.ToInt32(data, 0x3C);
                if (peOffset < 0 || peOffset + 24 >= data.Length
                    || data[peOffset] != (byte)'P' || data[peOffset + 1] != (byte)'E'
                    || data[peOffset + 2] != 0 || data[peOffset + 3] != 0)
                {
                    return true;
                }

                ushort sectionCount = BitConverter.ToUInt16(data, peOffset + 6);
                ushort optionalHeaderSize = BitConverter.ToUInt16(data, peOffset + 20);
                int optOffset = peOffset + 24;
                if (optOffset + optionalHeaderSize > data.Length)
                {
                    return true;
                }

                ushort magic = BitConverter.ToUInt16(data, optOffset);
                int dataDirOffset = optOffset + (magic == 0x20B ? 112 : 96);
                if (dataDirOffset + 16 > data.Length)
                {
                    return true;
                }

                uint importRva = BitConverter.ToUInt32(data, dataDirOffset + 8);
                if (importRva == 0)
                {
                    return false;
                }

                int sectionsOffset = optOffset + optionalHeaderSize;
                int importFileOffset = RvaToFileOffset(data, sectionsOffset, sectionCount, importRva);
                if (importFileOffset < 0)
                {
                    return true;
                }

                for (int desc = importFileOffset; desc + 20 <= data.Length; desc += 20)
                {
                    uint nameRva = BitConverter.ToUInt32(data, desc + 12);
                    if (nameRva == 0)
                    {
                        break;
                    }

                    int nameOffset = RvaToFileOffset(data, sectionsOffset, sectionCount, nameRva);
                    if (nameOffset < 0)
                    {
                        continue;
                    }

                    int end = nameOffset;
                    while (end < data.Length && data[end] != 0)
                    {
                        end++;
                    }

                    string importedName = Encoding.ASCII.GetString(data, nameOffset, end - nameOffset);
                    if (string.Equals(importedName, targetDllName, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TacOpsWindowsBuilder] PE import scan failed for '{peFilePath}' (preserving '{targetDllName}' conservatively): {ex.Message}");
                return true;
            }
        }

        private static int RvaToFileOffset(byte[] data, int sectionsOffset, ushort sectionCount, uint rva)
        {
            for (int i = 0; i < sectionCount; i++)
            {
                int sec = sectionsOffset + i * 40;
                if (sec + 40 > data.Length)
                {
                    break;
                }

                uint virtualSize = BitConverter.ToUInt32(data, sec + 8);
                uint virtualAddress = BitConverter.ToUInt32(data, sec + 12);
                uint rawSize = BitConverter.ToUInt32(data, sec + 16);
                uint rawPointer = BitConverter.ToUInt32(data, sec + 20);
                uint span = virtualSize > rawSize ? virtualSize : rawSize;

                if (rva >= virtualAddress && rva < virtualAddress + span)
                {
                    long mapped = rawPointer + (rva - virtualAddress);
                    if (mapped >= 0 && mapped < data.Length)
                    {
                        return (int)mapped;
                    }
                }
            }

            return -1;
        }

        private static void BuildUpdater(string root, string destination)
        {
            string compiler = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "Microsoft.NET", "Framework64", "v4.0.30319", "csc.exe");
            string output = Path.Combine(destination, TacOps.Updates.EncoreRelease.Tool);
            var start = new System.Diagnostics.ProcessStartInfo(compiler,
                "/out:\"" + output + "\" @Tools\\Updater\\compile.rsp") {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            using (var job = System.Diagnostics.Process.Start(start))
            {
                string report = job.StandardOutput.ReadToEnd();
                job.WaitForExit();
                if (job.ExitCode != 0 || !File.Exists(output)) throw new BuildFailedException(report);
            }
        }

        private static bool CopyShippingDoc(string srcPath, string dstPath, bool normalizeCrlf)
        {
            if (!File.Exists(srcPath))
            {
                Debug.LogWarning($"[TacOpsWindowsBuilder] Shipping doc not found (skipped): {srcPath}");
                return false;
            }

            if (normalizeCrlf)
            {
                string text = File.ReadAllText(srcPath, Encoding.UTF8);
                text = text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
                File.WriteAllText(dstPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            else
            {
                File.Copy(srcPath, dstPath, overwrite: true);
            }

            return true;
        }

        private static long ComputeDirectorySize(string dirPath)
        {
            if (!Directory.Exists(dirPath))
            {
                return 0;
            }

            long total = 0;
            string[] files = Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    total += new FileInfo(files[i]).Length;
                }
                catch
                {
                    // Ignore transient IO access errors during audit logging
                }
            }

            return total;
        }

        private static void AppendLogToken(StringBuilder sb, string token)
        {
            if (sb.Length > 0)
            {
                sb.Append(", ");
            }
            sb.Append(token);
        }

        // =========================================================================
        // Win32 PE VS_VERSION_INFO Stamper (Zero External Tool Dependencies)
        // =========================================================================

#if UNITY_EDITOR_WIN
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr BeginUpdateResourceW(string pFileName, [MarshalAs(UnmanagedType.Bool)] bool bDeleteExistingResources);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UpdateResourceW(IntPtr hUpdate, IntPtr lpType, IntPtr lpName, ushort wLanguage, byte[] lpData, uint cbData);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EndUpdateResourceW(IntPtr hUpdate, [MarshalAs(UnmanagedType.Bool)] bool fDiscard);
#endif

        private static bool StampExecutableVersionInfo(string exePath)
        {
#if !UNITY_EDITOR_WIN
            return false;
#else
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                return false;
            }

            try
            {
                byte[] versionBlob = BuildVsVersionInfoBlob(
                    major: 1,
                    minor: 0,
                    build: 0,
                    revision: 0,
                    strings: new (string Key, string Value)[]
                    {
                        ("CompanyName", ReleaseCompanyName),
                        ("FileDescription", "Iron Killhouse - Tactical CQB FPS"),
                        ("FileVersion", ReleaseBundleVersion + ".0"),
                        ("InternalName", Path.GetFileNameWithoutExtension(OutputExeName)),
                        ("LegalCopyright", "Copyright (c) 2026 " + ReleaseCompanyName),
                        ("OriginalFilename", OutputExeName),
                        ("ProductName", ReleaseProductName),
                        ("ProductVersion", ReleaseBundleVersion)
                    });

                IntPtr hUpdate = BeginUpdateResourceW(exePath, false);
                if (hUpdate == IntPtr.Zero)
                {
                    Debug.LogWarning($"[TacOpsWindowsBuilder] BeginUpdateResourceW failed (err={Marshal.GetLastWin32Error()}) on {exePath}");
                    return false;
                }

                bool ok = false;
                try
                {
                    IntPtr rtVersion = (IntPtr)16;
                    IntPtr resId = (IntPtr)1;
                    // Unity's WindowsPlayer stub embeds RT_VERSION #1 under 0x0409 (en-US); replace it directly.
                    ok = UpdateResourceW(hUpdate, rtVersion, resId, 0x0409, versionBlob, (uint)versionBlob.Length);
                    if (!ok)
                    {
                        Debug.LogWarning($"[TacOpsWindowsBuilder] UpdateResourceW(RT_VERSION) failed (err={Marshal.GetLastWin32Error()})");
                    }
                }
                finally
                {
                    if (!EndUpdateResourceW(hUpdate, !ok))
                    {
                        Debug.LogWarning($"[TacOpsWindowsBuilder] EndUpdateResourceW failed (err={Marshal.GetLastWin32Error()})");
                        ok = false;
                    }
                }

                if (ok)
                {
                    Debug.Log($"[TacOpsWindowsBuilder] Stamped Windows PE VersionInfo onto {exePath} ({ReleaseProductName} v{ReleaseBundleVersion} by {ReleaseCompanyName}).");
                }
                return ok;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TacOpsWindowsBuilder] PE VersionInfo stamp skipped: {ex.Message}");
                return false;
            }
#endif
        }

        private static byte[] BuildVsVersionInfoBlob(
            ushort major,
            ushort minor,
            ushort build,
            ushort revision,
            (string Key, string Value)[] strings)
        {
            byte[] stringTableBlock = BuildStringTableBlock("040904B0", strings);
            byte[] stringFileInfoBlock = BuildContainerBlock("StringFileInfo", new[] { stringTableBlock });
            byte[] varEntryBlock = BuildVarTranslationBlock(0x0409, 0x04B0);
            byte[] varFileInfoBlock = BuildContainerBlock("VarFileInfo", new[] { varEntryBlock });

            using (var ms = new MemoryStream(1024))
            using (var bw = new BinaryWriter(ms, Encoding.Unicode))
            {
                long startPos = ms.Position;
                bw.Write((ushort)0);  // wLength (patched at end)
                bw.Write((ushort)52); // wValueLength = sizeof(VS_FIXEDFILEINFO)
                bw.Write((ushort)0);  // wType = binary
                WriteNullTerminatedUtf16(bw, "VS_VERSION_INFO");
                PadTo4Bytes(ms);

                // VS_FIXEDFILEINFO (52 bytes)
                uint verMs = ((uint)major << 16) | minor;
                uint verLs = ((uint)build << 16) | revision;
                bw.Write(0xFEEF04BDu); // dwSignature
                bw.Write(0x00010000u); // dwStrucVersion
                bw.Write(verMs);       // dwFileVersionMS
                bw.Write(verLs);       // dwFileVersionLS
                bw.Write(verMs);       // dwProductVersionMS
                bw.Write(verLs);       // dwProductVersionLS
                bw.Write(0x0000003Fu); // dwFileFlagsMask
                bw.Write(0x00000000u); // dwFileFlags
                bw.Write(0x00040004u); // dwFileOS = VOS_NT_WINDOWS32
                bw.Write(0x00000001u); // dwFileType = VFT_APP
                bw.Write(0x00000000u); // dwFileSubtype
                bw.Write(0x00000000u); // dwFileDateMS
                bw.Write(0x00000000u); // dwFileDateLS

                PadTo4Bytes(ms);
                bw.Write(stringFileInfoBlock);
                PadTo4Bytes(ms);
                bw.Write(varFileInfoBlock);

                long endPos = ms.Position;
                ms.Position = startPos;
                bw.Write((ushort)(endPos - startPos));
                ms.Position = endPos;
                return ms.ToArray();
            }
        }

        private static byte[] BuildStringTableBlock(string langCodePageHex, (string Key, string Value)[] entries)
        {
            var children = new List<byte[]>(entries.Length);
            for (int i = 0; i < entries.Length; i++)
            {
                children.Add(BuildStringEntryBlock(entries[i].Key, entries[i].Value));
            }
            return BuildContainerBlock(langCodePageHex, children);
        }

        private static byte[] BuildStringEntryBlock(string key, string value)
        {
            string safeVal = value ?? string.Empty;
            using (var ms = new MemoryStream(128))
            using (var bw = new BinaryWriter(ms, Encoding.Unicode))
            {
                bw.Write((ushort)0);                    // wLength (patched)
                bw.Write((ushort)(safeVal.Length + 1)); // wValueLength in WCHARs incl. NUL
                bw.Write((ushort)1);                    // wType = text
                WriteNullTerminatedUtf16(bw, key);
                PadTo4Bytes(ms);
                WriteNullTerminatedUtf16(bw, safeVal);

                long endPos = ms.Position;
                ms.Position = 0;
                bw.Write((ushort)endPos);
                ms.Position = endPos;
                return ms.ToArray();
            }
        }

        private static byte[] BuildVarTranslationBlock(ushort langId, ushort codePage)
        {
            using (var ms = new MemoryStream(64))
            using (var bw = new BinaryWriter(ms, Encoding.Unicode))
            {
                bw.Write((ushort)0); // wLength (patched)
                bw.Write((ushort)4); // wValueLength = 4 bytes
                bw.Write((ushort)0); // wType = binary
                WriteNullTerminatedUtf16(bw, "Translation");
                PadTo4Bytes(ms);
                bw.Write(langId);
                bw.Write(codePage);

                long endPos = ms.Position;
                ms.Position = 0;
                bw.Write((ushort)endPos);
                ms.Position = endPos;
                return ms.ToArray();
            }
        }

        private static byte[] BuildContainerBlock(string key, IReadOnlyList<byte[]> children)
        {
            using (var ms = new MemoryStream(512))
            using (var bw = new BinaryWriter(ms, Encoding.Unicode))
            {
                bw.Write((ushort)0); // wLength (patched)
                bw.Write((ushort)0); // wValueLength
                bw.Write((ushort)1); // wType = text
                WriteNullTerminatedUtf16(bw, key);
                for (int i = 0; i < children.Count; i++)
                {
                    PadTo4Bytes(ms);
                    bw.Write(children[i]);
                }

                long endPos = ms.Position;
                ms.Position = 0;
                bw.Write((ushort)endPos);
                ms.Position = endPos;
                return ms.ToArray();
            }
        }

        private static void WriteNullTerminatedUtf16(BinaryWriter bw, string text)
        {
            byte[] bytes = Encoding.Unicode.GetBytes(text ?? string.Empty);
            bw.Write(bytes);
            bw.Write((ushort)0);
        }

        private static void PadTo4Bytes(MemoryStream ms)
        {
            while ((ms.Position & 3) != 0)
            {
                ms.WriteByte(0);
            }
        }
    }
}
