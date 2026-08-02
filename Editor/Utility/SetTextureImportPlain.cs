namespace MaterialLab.Editor
{
	using System.Collections.Generic;
	using System.Linq;

	using UnityEditor;

	using UnityEngine;

	public static class SetTextureImportPlain
	{
		// Textures dropped into the project from outside often land as Sprite (2D and UI) because of
		// the project's 2D-ish default. For material work they need to be Default.
		// Normal maps (and anything else deliberately typed) are left alone.

		private const string MenuPath = MaterialLabMenu.MenuPathBase + "Set Texture Import As Plain";

		[MenuItem(MenuPath, true)]
		public static bool SetPlainValidate()
		{
			return Selection.objects.Any(IsTextureOrFolder);
		}

		[MenuItem(MenuPath)]
		public static void SetPlain()
		{
			var texturePaths = CollectTexturePaths(Selection.objects);
			if (texturePaths.Count == 0)
			{
				Debug.Log("SetTextureImportPlain: No textures found in selection.");
				return;
			}

			var changed = new List<string>();

			try
			{
				for (int i = 0; i < texturePaths.Count; i++)
				{
					var texturePath = texturePaths[i];

					if (EditorUtility.DisplayCancelableProgressBar("Set Texture Import As Plain",
																   texturePath,
																   (float)i / texturePaths.Count))
					{
						break;
					}

					if (AssetImporter.GetAtPath(texturePath) is not TextureImporter textureImporter)
					{
						continue;
					}

					if (textureImporter.textureType != TextureImporterType.Sprite)
					{
						continue;
					}

					textureImporter.textureType = TextureImporterType.Default;
					textureImporter.SaveAndReimport();
					changed.Add(texturePath);
				}
			}
			finally
			{
				EditorUtility.ClearProgressBar();
			}

			if (changed.Count == 0)
			{
				Debug.Log($"SetTextureImportPlain: Checked {texturePaths.Count} texture(s), none were Sprite.");
				return;
			}

			Debug.Log(
				$"SetTextureImportPlain: Switched {changed.Count} of {texturePaths.Count} texture(s) to Default:\n{string.Join("\n", changed)}");
		}

		private static bool IsTextureOrFolder(Object obj)
		{
			if (obj is Texture) return true;

			var assetPath = AssetDatabase.GetAssetPath(obj);
			return !string.IsNullOrEmpty(assetPath) && AssetDatabase.IsValidFolder(assetPath);
		}

		private static List<string> CollectTexturePaths(Object[] selection)
		{
			var folders = new List<string>();
			var paths = new List<string>();
			var seen = new HashSet<string>();

			foreach (var obj in selection)
			{
				var assetPath = AssetDatabase.GetAssetPath(obj);
				if (string.IsNullOrEmpty(assetPath))
				{
					continue;
				}

				if (AssetDatabase.IsValidFolder(assetPath))
				{
					folders.Add(assetPath);
					continue;
				}

				if (obj is Texture && seen.Add(assetPath))
				{
					paths.Add(assetPath);
				}
			}

			if (folders.Count > 0)
			{
				// FindAssets already recurses into subfolders.
				foreach (var guid in AssetDatabase.FindAssets("t:Texture", folders.ToArray()))
				{
					var assetPath = AssetDatabase.GUIDToAssetPath(guid);
					if (!string.IsNullOrEmpty(assetPath) && seen.Add(assetPath))
					{
						paths.Add(assetPath);
					}
				}
			}

			return paths;
		}
	}
}
