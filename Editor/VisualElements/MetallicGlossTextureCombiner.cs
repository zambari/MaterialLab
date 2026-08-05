namespace MaterialLab.Editor
{
	using System;
	using System.Collections.Generic;

	using UnityEngine;
	using UnityEngine.UIElements;

	/// <summary>
	/// Builds one packed metallic/gloss map (metallic in RGB, smoothness in alpha) from
	/// two source textures, and writes it out as a new asset.
	/// <para>
	/// Creating the map is all this does. Tweaking an existing packed map, previewing it
	/// on a mesh, and re-pointing materials belong to <see cref="MetallicEditTab"/> - so
	/// the only save offered here is "as new", and the source textures are never touched.
	/// </para>
	/// </summary>
	public class MetallicGlossTextureCombiner : VisualElement
	{
		private TextureAdjustElement leftAdjust;
		private TextureAdjustElement rightAdjust;

		/// <summary>Build from a matcher over 2-3 selected textures: metallic + smoothness/roughness.</summary>
		public MetallicGlossTextureCombiner(
			TextureAssetMatcher matcher,
			IList<string> createdFiles,
			Action<Texture2D> onAssetSaved = null,
			int buttonWidth = 150)
		{
			BuildEditor(
				matcher.Metallic,
				matcher.Smoothness ?? matcher.Roughness,
				matcher.Metallic,
				"Metallic (RGB):",
				"Smoothness (Alpha):",
				matcher.Main,
				createdFiles,
				onAssetSaved,
				buttonWidth);
		}

		private void BuildEditor(
			Texture2D leftTexture,
			Texture2D rightTexture,
			Texture2D pathSourceForSave,
			string leftLabel,
			string rightLabel,
			Texture2D mainPreview,
			IList<string> createdFiles,
			Action<Texture2D> onAssetSaved,
			int buttonWidth)
		{
			var texturePreviewRow = new VisualElement { style = { flexDirection = FlexDirection.Row } };
			if (mainPreview != null)
				texturePreviewRow.Add(GetPreviewWithLabel(mainPreview, "Source"));
			texturePreviewRow.Add(GetPreviewWithLabel(leftTexture, leftLabel));
			texturePreviewRow.Add(GetPreviewWithLabel(rightTexture, rightLabel));
			texturePreviewRow.AddBorder();

			leftAdjust = new TextureAdjustElement(leftTexture, leftLabel);
			rightAdjust = new TextureAdjustElement(rightTexture, rightLabel);

			Add(texturePreviewRow);
			Add(leftAdjust);
			Add(rightAdjust);

			if (leftTexture == null || rightTexture == null)
			{
				Add(new Label("Error: both channel textures are required."));
				return;
			}

			if (leftTexture.width != rightTexture.width || leftTexture.height != rightTexture.height)
			{
				Add(new Label("Error: channel textures have different sizes."));
				return;
			}

			var addTimeStamp = new Toggle("Add Timestamp") { value = true };
			var swapAlphaColor = new Toggle("Swap alpha and color") { value = false };

			Texture2D GetCombinedTexture()
			{
				var rgb = leftAdjust?.ProcessedTexture;
				var alpha = rightAdjust?.ProcessedTexture;
				if (swapAlphaColor.value) (rgb, alpha) = (alpha, rgb);

				return MetallicGlossCompose.Combine(rgb, alpha);
			}

			var saveRow = new TextureThreeWaySaveRow(
				createdFiles,
				onAssetSaved,
				buttonWidth,
				"combine",
				TextureSaveOptions.SaveAsNew);
			saveRow.SetContext(
				pathSourceForSave,
				GetCombinedTexture,
				() => addTimeStamp.value ? MaterialLabFileUtils.GetTimestampSuffix() : "combined");

			Add(addTimeStamp);
			Add(swapAlphaColor);
			Add(saveRow);
			Add(
				new LabelInfo(
					"The combined map is written to a new asset next to the metallic texture. " +
					"To tweak it against the mesh afterwards, select it (or the material using it) in the Metallic Edit tab."));
		}

		private VisualElement GetPreviewWithLabel(Texture2D texture, string label)
		{
			if (texture == null) return null;

			var content = new VisualElement();
			content.style.marginLeft = 10;
			content.Add(new Label(label));
			content.Add(new TexturePreview(texture));
			return content;
		}
	}
}
