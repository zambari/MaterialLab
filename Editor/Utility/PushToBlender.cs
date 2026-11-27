namespace MaterialLab.Editor
{
	using System;
	using System.Diagnostics;
	using System.IO;

	using UnityEditor;

	using UnityEngine;

	/// <summary>Opens selected model assets in Blender and installs the round-trip helper.</summary>
	public static class PushToBlender
	{
		private const string MenuPath = MaterialLabMenu.MenuPathBase + "Push To Blender";

		private static bool IsSupportedExtension(string ext)
		{
			return string.Equals(ext, ".fbx", StringComparison.OrdinalIgnoreCase) ||
			       string.Equals(ext, ".dae", StringComparison.OrdinalIgnoreCase) ||
			       string.Equals(ext, ".blend", StringComparison.OrdinalIgnoreCase);
		}

		private static bool TryGetSelectedModelAssetPath(out string assetPath)
		{
			assetPath = null;

			if (TryGetModelAssetPath(Selection.activeObject, out assetPath))
			{
				return true;
			}

			// Project-window selections are most reliably represented by GUIDs.
			var selectedGuids = Selection.assetGUIDs;
			if (selectedGuids != null)
			{
				for (int i = 0; i < selectedGuids.Length; i++)
				{
					var selectedAssetPath = AssetDatabase.GUIDToAssetPath(selectedGuids[i]);
					if (IsSupportedModelPath(selectedAssetPath))
					{
						assetPath = selectedAssetPath;
						return true;
					}
				}
			}

			// Hierarchy and Inspector selections are represented by objects/components.
			var selectedObjects = Selection.objects;
			if (selectedObjects == null)
			{
				return false;
			}

			for (int i = 0; i < selectedObjects.Length; i++)
			{
				if (TryGetModelAssetPath(selectedObjects[i], out assetPath))
				{
					return true;
				}
			}

			return false;
		}

		private static bool TryGetModelAssetPath(UnityEngine.Object obj, out string assetPath)
		{
			assetPath = null;
			if (obj == null)
			{
				return false;
			}

			if (obj is SkinnedMeshRenderer skin && TryGetMeshAssetPath(skin.sharedMesh, out assetPath))
			{
				return true;
			}

			if (obj is MeshFilter filter && TryGetMeshAssetPath(filter.sharedMesh, out assetPath))
			{
				return true;
			}

			var directPath = AssetDatabase.GetAssetPath(obj);
			if (IsSupportedModelPath(directPath))
			{
				assetPath = directPath;
				return true;
			}

			var go = obj as GameObject;
			if (go == null && obj is Component component)
			{
				go = component.gameObject;
			}

			if (go == null)
			{
				return false;
			}

			var skinnedRenderers = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
			for (int i = 0; i < skinnedRenderers.Length; i++)
			{
				if (TryGetMeshAssetPath(skinnedRenderers[i].sharedMesh, out assetPath))
				{
					return true;
				}
			}

			var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
			for (int i = 0; i < meshFilters.Length; i++)
			{
				if (TryGetMeshAssetPath(meshFilters[i].sharedMesh, out assetPath))
				{
					return true;
				}
			}

			return false;
		}

		private static bool TryGetMeshAssetPath(Mesh mesh, out string assetPath)
		{
			assetPath = mesh == null ? null : AssetDatabase.GetAssetPath(mesh);
			return IsSupportedModelPath(assetPath);
		}

		private static bool IsSupportedModelPath(string assetPath)
		{
			return !string.IsNullOrEmpty(assetPath) && IsSupportedExtension(Path.GetExtension(assetPath));
		}

		[MenuItem(MenuPath, true)]
		public static bool Validate()
		{
			return CanOpenSelection();
		}

		/// <summary>Whether the current Unity selection resolves to one supported model asset.</summary>
		public static bool CanOpenSelection()
		{
			return TryGetSelectedModelAssetPath(out _);
		}

		/// <summary>Whether the current selection is a Blend file that Blender opens directly.</summary>
		public static bool IsBlendFileSelected()
		{
			return TryGetSelectedModelAssetPath(out var assetPath) &&
			       string.Equals(Path.GetExtension(assetPath), ".blend", StringComparison.OrdinalIgnoreCase);
		}

		[MenuItem(MenuPath)]
		public static void Execute()
		{
			if (!Validate())
			{
				UnityEngine.Debug.LogWarning("PushToBlender: Menu executed with invalid state. Aborting.");
				return;
			}

			if (!TryGetBlenderExecutable(out var blenderExe))
			{
				UnityEngine.Debug.LogError(
					$"PushToBlender: No Blender installation found. Searched:\n  {DescribeSearchRoots()}");
				return;
			}

			if (!TryGetSelectedModelAssetPath(out var assetPath))
			{
				UnityEngine.Debug.LogError("PushToBlender: Could not resolve an FBX/DAE asset from the current selection.");
				return;
			}

			var projectRoot = Path.GetDirectoryName(Application.dataPath);
			if (string.IsNullOrEmpty(projectRoot) || string.IsNullOrEmpty(assetPath))
			{
				UnityEngine.Debug.LogError("PushToBlender: Could not resolve project root or asset path.");
				return;
			}

			var modelFullPath = Path.Combine(projectRoot, assetPath);
			if (!File.Exists(modelFullPath))
			{
				UnityEngine.Debug.LogError($"PushToBlender: Model file not found on disk: {modelFullPath}");
				return;
			}

			// Use forward slashes for Blender/Python path handling.
			var modelPathForPython = modelFullPath.Replace("\\", "/");
			var ext = Path.GetExtension(assetPath);
			string arguments;
			if (string.Equals(ext, ".blend", StringComparison.OrdinalIgnoreCase))
			{
				arguments = $"\"{modelFullPath}\"";
			}
			else
			{
				var importCall = string.Equals(ext, ".dae", StringComparison.OrdinalIgnoreCase)
					? $"bpy.ops.wm.collada_import(filepath=r'{modelPathForPython}')"
					: $"bpy.ops.import_scene.fbx(filepath=r'{modelPathForPython}')";
				var pythonExpr =
					$"import bpy; bpy.context.scene['fbx_roundtrip_source_path']=r'{modelPathForPython}'; bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(); {importCall}";
				arguments = $"--python-expr \"{pythonExpr}\"";
			}

			// Run with the full UI so the file stays open for editing.
			var startInfo = new ProcessStartInfo
			{
				FileName = blenderExe,
				Arguments = arguments,
				UseShellExecute = false,
				CreateNoWindow = true,
			};

			try
			{
				UnityEngine.Debug.Log($"PushToBlender: Executing:\n\"{blenderExe}\" {arguments}");

				var process = Process.Start(startInfo);
				if (process == null)
				{
					UnityEngine.Debug.LogError("PushToBlender: Failed to start Blender process.");
					return;
				}

				var fileInfo = new FileInfo(modelFullPath);
				var fileSizeKb = fileInfo.Length / 1024f;
				var fileName = Path.GetFileName(modelFullPath);

				UnityEngine.Debug.Log(
					$"PushToBlender: Launched Blender for '{fileName}' ({fileSizeKb:F1} KB)\nModel: {modelFullPath} | Blender: {blenderExe}");
			}
			catch (Exception ex)
			{
				UnityEngine.Debug.LogError($"PushToBlender: Exception while starting Blender: {ex}");
			}
		}

		// User-selected Blender, falling back to the newest discovered installation.
		private static bool TryGetBlenderExecutable(out string path)
		{
			if (BlenderLocator.TryGetPreferredInstall(out var install))
			{
				path = install.ExecutablePath;
				return true;
			}

			path = null;
			return false;
		}

		private static string DescribeSearchRoots()
		{
			return string.Join("\n  ", BlenderLocator.GetSearchRoots());
		}

		/// <summary>Copies the bundled round-trip add-on to one specific Blender installation.</summary>
		public static bool UpdateFbxToolsScript(BlenderLocator.BlenderInstall install)
		{
			if (!install.IsValid)
			{
				UnityEngine.Debug.LogError(
					"PushToBlender: Cannot update the FBX tools script for an invalid Blender installation.");
				return false;
			}

			// Locate the source fbx_roundtrip.py asset within the project, regardless of package root.
			// Use a name-only search so it also matches .py files imported as DefaultAsset.
			var guids = AssetDatabase.FindAssets("fbx_roundtrip");
			if (guids == null || guids.Length == 0)
			{
				UnityEngine.Debug.LogError("PushToBlender: Could not find 'fbx_roundtrip.py' in the project.");
				return false;
			}

			if (guids.Length > 1)
			{
				UnityEngine.Debug.LogWarning(
					"PushToBlender: Multiple assets named 'fbx_roundtrip' found. Using the first match.");
			}

			var sourcePath = AssetDatabase.GUIDToAssetPath(guids[0]);
			if (string.IsNullOrEmpty(sourcePath))
			{
				UnityEngine.Debug.LogError("PushToBlender: Resolved GUID for 'fbx_roundtrip' but path was empty.");
				return false;
			}

			var projectRoot = Path.GetDirectoryName(Application.dataPath);
			if (string.IsNullOrEmpty(projectRoot))
			{
				UnityEngine.Debug.LogError("PushToBlender: Could not resolve project root when updating FBX tools script.");
				return false;
			}

			var sourceFullPath = Path.Combine(projectRoot, sourcePath);
			if (!File.Exists(sourceFullPath))
			{
				UnityEngine.Debug.LogError($"PushToBlender: Source FBX tools script not found on disk: {sourceFullPath}");
				return false;
			}

			var targetAddonDir = BlenderLocator.GetUserAddonDir(install);
			if (string.IsNullOrEmpty(targetAddonDir))
			{
				UnityEngine.Debug.LogError(
					"PushToBlender: Could not resolve %APPDATA% when updating FBX tools script.");
				return false;
			}

			var scriptVersion = BumpAndReadVersion(sourceFullPath);

			try
			{
				// The profile folder may not exist yet if this Blender has never been launched.
				Directory.CreateDirectory(targetAddonDir);
				var targetPath = Path.Combine(targetAddonDir, "fbx_roundtrip.py");
				File.Copy(sourceFullPath, targetPath, true);

				UnityEngine.Debug.Log(
					$"PushToBlender: Updated FBX tools script{scriptVersion} for Blender {install.VersionFolder}.\nFrom: {sourceFullPath}\nTo:   {targetPath}");
				return true;
			}
			catch (Exception ex)
			{
				UnityEngine.Debug.LogError(
					$"PushToBlender: Error copying FBX tools script for Blender {install.VersionFolder} to '{targetAddonDir}': {ex}");
				return false;
			}
		}

		// Increments the patch component of the bl_info "version" tuple in-place and returns
		// a display suffix such as " v1.7.1". Returns "" if the tuple cannot be parsed.
		private static string BumpAndReadVersion(string pyPath)
		{
			var lines = File.ReadAllLines(pyPath);
			for (int i = 0; i < lines.Length; i++)
			{
				var trimmed = lines[i].Trim();
				if (!trimmed.StartsWith("\"version\"")) continue;

				var parenOpen = trimmed.IndexOf('(');
				var parenClose = trimmed.IndexOf(')');
				if (parenOpen < 0 || parenClose <= parenOpen) break;

				var parts = trimmed
					.Substring(parenOpen + 1, parenClose - parenOpen - 1)
					.Split(',');

				var nums = new int[3];
				for (int j = 0; j < parts.Length && j < 3; j++)
				{
					int.TryParse(parts[j].Trim(), out nums[j]);
				}

				nums[2]++;
				var newTuple = $"({nums[0]}, {nums[1]}, {nums[2]})";
				lines[i] = lines[i].Substring(0, lines[i].IndexOf('(')) + newTuple + ",";
				File.WriteAllLines(pyPath, lines);

				return $" v{nums[0]}.{nums[1]}.{nums[2]}";
			}

			return "";
		}
	}
}
