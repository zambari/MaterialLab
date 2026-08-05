namespace MaterialLab.Editor
{
	using System;
	using System.Collections.Generic;
	using System.IO;

	using UnityEditor;

	using UnityEngine;

	/// <summary>
	/// Duplicates a material into its own asset and hangs it on a single renderer slot,
	/// so an edit can be committed without touching the material everything else uses.
	/// The original stays exactly as it was, which is what makes A/B possible.
	/// </summary>
	internal static class MaterialForkHelper
	{
		/// <summary>
		/// Copies the material at <paramref name="materialIndex"/> to a new asset and
		/// assigns the copy to that slot only. Created paths are appended to
		/// <paramref name="createdFiles"/> so the tab's Undo File Creation can remove them.
		/// Returns the new material, or null if there was nothing to copy.
		/// </summary>
		public static Material ForkToRenderer(Renderer renderer, int materialIndex, IList<string> createdFiles)
		{
			if (renderer == null) return null;

			var materials = renderer.sharedMaterials;
			if (materials == null || materialIndex < 0 || materialIndex >= materials.Length) return null;

			var source = materials[materialIndex];
			if (source == null) return null;

			var path = GetVariantPath(source);

			// A copy constructor rather than AssetDatabase.CopyAsset: it carries over shader,
			// properties and keywords, and works for materials with no asset of their own
			// (built-in materials live outside Assets and cannot be copied by path).
			var variant = new Material(source) { name = Path.GetFileNameWithoutExtension(path) };

			AssetDatabase.CreateAsset(variant, path);
			AssetDatabase.SaveAssets();

			createdFiles?.Add(path);
			createdFiles?.Add(path + ".meta");

			AssignToRenderer(renderer, materialIndex, variant);
			return variant;
		}

		/// <summary>Puts <paramref name="material"/> into one slot of the renderer, leaving the others alone.</summary>
		public static void AssignToRenderer(Renderer renderer, int materialIndex, Material material)
		{
			if (renderer == null || material == null) return;

			var materials = renderer.sharedMaterials;
			if (materials == null || materialIndex < 0 || materialIndex >= materials.Length) return;
			if (materials[materialIndex] == material) return;

			Undo.RecordObject(renderer, "Assign Material Variant");
			var updated = (Material[])materials.Clone();
			updated[materialIndex] = material;
			renderer.sharedMaterials = updated;
			EditorUtility.SetDirty(renderer);
		}

		private static string GetVariantPath(Material source)
		{
			var sourcePath = AssetDatabase.GetAssetPath(source);

			// Built-in materials report a path outside Assets, which is not a place we can write.
			var directory = !string.IsNullOrEmpty(sourcePath) &&
							sourcePath.StartsWith("Assets", StringComparison.OrdinalIgnoreCase)
				? Path.GetDirectoryName(sourcePath)
				: "Assets";
			if (string.IsNullOrEmpty(directory)) directory = "Assets";

			var baseName = MaterialLabFileUtils.MakeSafeFileName(source.name);
			if (string.IsNullOrWhiteSpace(baseName)) baseName = "Material";

			var candidate = Path.Combine(
				directory,
				$"{baseName}_variant_{MaterialLabFileUtils.GetTimestampSuffix()}.mat");
			return MaterialLabFileUtils.GetUniquePath(candidate).Replace('\\', '/');
		}
	}
}
