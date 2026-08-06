namespace MaterialLab.Editor
{
	using System;
	using System.Collections.Generic;
	using System.IO;
	using System.Text.RegularExpressions;

	using UnityEditor;

	/// <summary>
	/// Discovers Blender installations on disk instead of relying on a hard-coded version list,
	/// so installing/uninstalling a Blender release is picked up automatically.
	/// Results are ordered newest version first.
	/// </summary>
	public static class BlenderLocator
	{
		private const string PreferredExecutableEditorPrefsKey = "MaterialLab.PreferredBlenderExecutable";

		public readonly struct BlenderInstall
		{
			public BlenderInstall(Version version, string versionFolder, string installDir, string executablePath)
			{
				Version = version;
				VersionFolder = versionFolder;
				InstallDir = installDir;
				ExecutablePath = executablePath;
			}

			/// <summary>Parsed version, used for ordering.</summary>
			public Version Version { get; }

			/// <summary>Major.minor as Blender itself names things, e.g. "5.2". Matches the user profile folder.</summary>
			public string VersionFolder { get; }

			public string InstallDir { get; }

			public string ExecutablePath { get; }

			public bool IsValid => !string.IsNullOrEmpty(ExecutablePath);
		}

		private const double CacheSeconds = 30d;

		// Matches "5.2", "Blender 5.2", "blender-5.2.1-windows-x64", ...
		private static readonly Regex VersionInName = new Regex(@"(\d+)\.(\d+)(?:\.(\d+))?", RegexOptions.Compiled);

		private static BlenderInstall[] cachedInstalls;
		private static DateTime cacheTimeUtc;

		/// <summary>
		/// All Blender installations found, newest first. Cached briefly so menu validation stays cheap.
		/// </summary>
		public static IReadOnlyList<BlenderInstall> GetInstalls()
		{
			if (cachedInstalls != null && (DateTime.UtcNow - cacheTimeUtc).TotalSeconds < CacheSeconds)
			{
				return cachedInstalls;
			}

			cachedInstalls = Discover();
			cacheTimeUtc = DateTime.UtcNow;
			return cachedInstalls;
		}

		/// <summary>Forces the next <see cref="GetInstalls"/> call to rescan the disk.</summary>
		public static void InvalidateCache()
		{
			cachedInstalls = null;
		}

		/// <summary>Newest installed Blender, or an invalid struct when none was found.</summary>
		public static bool TryGetNewestInstall(out BlenderInstall install)
		{
			var installs = GetInstalls();
			if (installs.Count > 0)
			{
				install = installs[0];
				return true;
			}

			install = default;
			return false;
		}

		/// <summary>
		/// Returns the explicitly preferred Blender installation when it is still available.
		/// If there is no valid preference, the newest detected installation is used.
		/// </summary>
		public static bool TryGetPreferredInstall(out BlenderInstall install)
		{
			var installs = GetInstalls();
			var preferredExecutable = EditorPrefs.GetString(PreferredExecutableEditorPrefsKey, string.Empty);

			if (!string.IsNullOrEmpty(preferredExecutable))
			{
				for (int i = 0; i < installs.Count; i++)
				{
					if (string.Equals(
						    installs[i].ExecutablePath,
						    preferredExecutable,
						    StringComparison.OrdinalIgnoreCase))
					{
						install = installs[i];
						return true;
					}
				}
			}

			return TryGetNewestInstall(out install);
		}

		/// <summary>Persists the Blender installation used by the Push To Blender menu command.</summary>
		public static void SetPreferredInstall(BlenderInstall install)
		{
			if (!install.IsValid)
			{
				throw new ArgumentException("A valid Blender installation is required.", nameof(install));
			}

			EditorPrefs.SetString(PreferredExecutableEditorPrefsKey, install.ExecutablePath);
		}

		/// <summary>
		/// Per-user add-on directory for an install, e.g.
		/// %APPDATA%\Blender Foundation\Blender\5.2\scripts\addons. Null when %APPDATA% is unavailable.
		/// The directory is not guaranteed to exist yet (Blender creates it on first run).
		/// </summary>
		public static string GetUserAddonDir(BlenderInstall install)
		{
			var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			if (string.IsNullOrEmpty(appData) || string.IsNullOrEmpty(install.VersionFolder))
			{
				return null;
			}

			return Path.Combine(appData, "Blender Foundation", "Blender", install.VersionFolder, "scripts", "addons");
		}

		/// <summary>Directories that were scanned, for diagnostics when nothing is found.</summary>
		public static IEnumerable<string> GetSearchRoots()
		{
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			foreach (var baseDir in new[]
			         {
				         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
				         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
				         Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
			         })
			{
				if (string.IsNullOrEmpty(baseDir))
				{
					continue;
				}

				foreach (var root in new[]
				         {
					         Path.Combine(baseDir, "Blender Foundation"),
					         Path.Combine(baseDir, "Steam", "steamapps", "common"),
				         })
				{
					if (seen.Add(root))
					{
						yield return root;
					}
				}
			}
		}

		private static BlenderInstall[] Discover()
		{
			var found = new List<BlenderInstall>();
			var seenExecutables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			foreach (var root in GetSearchRoots())
			{
				string[] candidates;
				try
				{
					if (!Directory.Exists(root))
					{
						continue;
					}

					candidates = Directory.GetDirectories(root);
				}
				catch (Exception)
				{
					// Unreadable root (permissions, disconnected drive) — just skip it.
					continue;
				}

				for (int i = 0; i < candidates.Length; i++)
				{
					if (TryReadInstall(candidates[i], out var install) &&
					    seenExecutables.Add(install.ExecutablePath))
					{
						found.Add(install);
					}
				}
			}

			found.Sort((a, b) => b.Version.CompareTo(a.Version));
			return found.ToArray();
		}

		private static bool TryReadInstall(string installDir, out BlenderInstall install)
		{
			install = default;

			if (string.IsNullOrEmpty(installDir))
			{
				return false;
			}

			string exePath;
			string[] subDirs;
			try
			{
				exePath = Path.Combine(installDir, "blender.exe");
				if (!File.Exists(exePath))
				{
					return false;
				}

				subDirs = Directory.GetDirectories(installDir);
			}
			catch (Exception)
			{
				return false;
			}

			// Every Blender install carries a resource folder named exactly after its major.minor
			// ("5.2"), which is also how the per-user profile folder is named. Prefer it over the
			// install folder name, which varies between installer, portable and Steam builds.
			string versionFolder = null;
			Version version = null;

			for (int i = 0; i < subDirs.Length; i++)
			{
				var name = Path.GetFileName(subDirs[i]);
				if (TryParseExactVersionFolder(name, out var candidate) &&
				    (version == null || candidate > version))
				{
					version = candidate;
					versionFolder = name;
				}
			}

			if (version == null)
			{
				// Fall back to whatever version is embedded in the folder name.
				var match = VersionInName.Match(Path.GetFileName(installDir) ?? string.Empty);
				if (!match.Success)
				{
					return false;
				}

				var major = int.Parse(match.Groups[1].Value);
				var minor = int.Parse(match.Groups[2].Value);
				version = new Version(major, minor);
				versionFolder = $"{major}.{minor}";
			}

			install = new BlenderInstall(version, versionFolder, installDir, exePath);
			return true;
		}

		// Only "<major>.<minor>" folder names qualify; anything else is a regular data folder.
		private static bool TryParseExactVersionFolder(string name, out Version version)
		{
			version = null;

			if (string.IsNullOrEmpty(name))
			{
				return false;
			}

			var parts = name.Split('.');
			if (parts.Length != 2 ||
			    !int.TryParse(parts[0], out var major) ||
			    !int.TryParse(parts[1], out var minor))
			{
				return false;
			}

			version = new Version(major, minor);
			return true;
		}
	}
}
