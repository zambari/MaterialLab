namespace MaterialLab.Editor
{
	using System;
	using System.Collections.Generic;
	using System.IO;
	using System.Linq;

	using MaterialLab.Tabs;

	using UnityEditor;

	using UnityEngine;
	using UnityEngine.UIElements;

	/// <summary>
	/// Takes 2-3 loose textures (metallic + roughness/smoothness) and produces one packed
	/// metallic/gloss map as a new asset. That is the whole job.
	/// <para>
	/// Editing an existing packed map - previewing it live on a mesh, overwriting it,
	/// re-pointing materials - is <see cref="MetallicEditTab"/>'s job. Keeping the two
	/// apart is why this tab only ever creates files and never overwrites one.
	/// </para>
	/// </summary>
	public class TextureCombinerTab : BaseLabTab
	{
		private const int ElementWidth = 150;

		private readonly VisualElement content;
		private readonly Label recognizedRolesLabel;
		private readonly List<string> createdFiles = new();

		/// <inheritdoc />
		public TextureCombinerTab() : base("Texture Combiner")
		{
			recognizedRolesLabel = new LabelInfo();
			Add(recognizedRolesLabel);

			content = new VisualElement();
			Add(content);
		}

		/// <inheritdoc />
		public override string Name => "Texture Combiner";

		protected override void OnSelectionChanged()
		{
			if (content == null) return;

			content.Clear();

			if (createdFiles.Count > 0)
			{
				content.Add(
					new Button(DeleteFilesCreatedInThisSession)
					{
						text = "Undo File Creation",
						style = { width = ElementWidth }
					});
			}

			var selectedTextures = Selection.objects.OfType<Texture2D>().ToArray();

			if (selectedTextures.Length == 0)
			{
				recognizedRolesLabel.text = "Recognized texture roles: None";
				content.Add(new LabelInfo("Select 2-3 textures (metallic + roughness or smoothness) to combine into one metallic/gloss map."));
				return;
			}

			var matcher = new TextureAssetMatcher(selectedTextures);
			var roles = matcher.GetRecognizedTextures();
			recognizedRolesLabel.text = roles.Count > 0
				? $"Recognized texture roles: {string.Join(", ", roles)}"
				: "Recognized texture roles: None";

			if (selectedTextures.Length == 1)
			{
				content.Add(
					new LabelInfo(
						"One texture selected - nothing to combine.\n" +
						"To tweak an existing metallic/gloss map (or split it back into two), use the Metallic Edit tab.\n" +
						"To combine, select 2-3 textures: metallic plus roughness or smoothness."));
				return;
			}

			if (selectedTextures.Length > 3)
			{
				content.Add(new LabelInfo($"{selectedTextures.Length} textures selected. Select 2-3: metallic plus roughness or smoothness."));
				return;
			}

			var autoApplyTarget = TryFindAutoApplyTarget(selectedTextures);
			Toggle autoApplyToggle = null;
			if (autoApplyTarget.HasValue)
			{
				autoApplyToggle = new Toggle("Auto apply to material")
				{
					value = true,
					tooltip = $"Point {autoApplyTarget.Value.material.name} at the combined texture after saving."
				};
				content.Add(autoApplyToggle);
			}

			void OnCombinedTextureSaved(Texture2D savedAsset)
			{
				if (autoApplyToggle?.value == true && autoApplyTarget.HasValue)
				{
					ApplyTextureToMaterial(
						autoApplyTarget.Value.material,
						autoApplyTarget.Value.texturePropertyName,
						savedAsset);
					EditorGUIUtility.PingObject(savedAsset);
					return;
				}

				Selection.activeObject = savedAsset;
				EditorGUIUtility.PingObject(savedAsset);
			}

			content.Add(new MetallicGlossTextureCombiner(matcher, createdFiles, OnCombinedTextureSaved, ElementWidth));
		}

		private static (Material material, string texturePropertyName)? TryFindAutoApplyTarget(Texture2D[] selectedTextures)
		{
			if (selectedTextures == null || selectedTextures.Length < 2) return null;

			var texturePaths = selectedTextures
							   .Select(AssetDatabase.GetAssetPath)
							   .Where(path => !string.IsNullOrEmpty(path))
							   .ToArray();
			if (texturePaths.Length != selectedTextures.Length) return null;

			var folderPath = GetFolderPath(texturePaths[0]);
			if (string.IsNullOrEmpty(folderPath)) return null;
			if (texturePaths.Any(path => !string.Equals(GetFolderPath(path), folderPath, StringComparison.OrdinalIgnoreCase)))
				return null;

			var materialPaths = AssetDatabase.FindAssets("t:Material", new[] { folderPath })
										   .Select(AssetDatabase.GUIDToAssetPath)
										   .Where(path => string.Equals(GetFolderPath(path), folderPath, StringComparison.OrdinalIgnoreCase))
										   .Distinct()
										   .ToArray();
			if (materialPaths.Length != 1) return null;

			var material = AssetDatabase.LoadAssetAtPath<Material>(materialPaths[0]);
			if (material == null) return null;

			foreach (var propertyName in MaterialShaderConventions.GetTexturePropertyNames(TextureRole.Metallic))
			{
				if (!material.HasProperty(propertyName)) continue;

				var assignedTexture = material.GetTexture(propertyName) as Texture2D;
				if (assignedTexture != null && selectedTextures.Contains(assignedTexture))
					return (material, propertyName);
			}

			return null;
		}

		private static string GetFolderPath(string assetPath)
		{
			return string.IsNullOrEmpty(assetPath)
				? null
				: Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
		}

		private static void ApplyTextureToMaterial(Material material, string texturePropertyName, Texture2D combinedTexture)
		{
			if (material == null || combinedTexture == null || string.IsNullOrEmpty(texturePropertyName)) return;
			if (!material.HasProperty(texturePropertyName)) return;
			if (material.GetTexture(texturePropertyName) == combinedTexture) return;

			Undo.RecordObject(material, "Auto Apply Combined Texture");
			material.SetTexture(texturePropertyName, combinedTexture);
			EditorUtility.SetDirty(material);
		}

		private void DeleteFilesCreatedInThisSession()
		{
			foreach (var path in createdFiles)
			{
				if (Path.GetExtension(path) != ".meta")
					Debug.Log($"Deleting {path}");
				File.Delete(path);
			}

			createdFiles.Clear();
			AssetDatabase.Refresh();
			OnSelectionChanged();
		}
	}
}
