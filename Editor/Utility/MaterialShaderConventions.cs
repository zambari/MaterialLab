namespace MaterialLab.Editor
{
	using System;

	using UnityEngine;
	using UnityEngine.Rendering;

	/// <summary>
	/// Shader selection and texture-property conventions for materials handled by MaterialLab.
	/// Keeps render-pipeline details out of the import and UI workflows.
	/// </summary>
	internal static class MaterialShaderConventions
	{
		private const string BuiltInLitShaderName = "Standard";
		private const string UniversalLitShaderName = "Universal Render Pipeline/Lit";
		private const string UniversalPipelineAssetTypeName =
			"UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset";

		private static readonly string[] AlbedoTexturePropertyNames = { "_BaseMap", "_MainTex" };
		private static readonly string[] MetallicTexturePropertyNames = { "_MetallicGlossMap", "_MetallicMap" };
		private static readonly string[] SpecularTexturePropertyNames = { "_SpecGlossMap" };
		private static readonly string[] NormalTexturePropertyNames = { "_BumpMap" };
		private static readonly string[] HeightTexturePropertyNames = { "_ParallaxMap" };
		private static readonly string[] OcclusionTexturePropertyNames = { "_OcclusionMap" };
		private static readonly string[] EmissionTexturePropertyNames = { "_EmissionMap" };
		private static readonly string[] NoTexturePropertyNames = Array.Empty<string>();

		public static Shader FindProjectLitShader()
		{
			var activePipeline = GraphicsSettings.currentRenderPipeline;
			if (activePipeline == null) return Shader.Find(BuiltInLitShaderName);

			return IsUniversalPipeline(activePipeline)
				? Shader.Find(UniversalLitShaderName)
				: null;
		}

		public static string[] GetTexturePropertyNames(TextureRole role)
		{
			return role switch
			{
				TextureRole.Main => AlbedoTexturePropertyNames,
				TextureRole.Albedo => AlbedoTexturePropertyNames,
				TextureRole.Metallic => MetallicTexturePropertyNames,
				TextureRole.Specular => SpecularTexturePropertyNames,
				TextureRole.Normal => NormalTexturePropertyNames,
				TextureRole.Height => HeightTexturePropertyNames,
				TextureRole.Occlusion => OcclusionTexturePropertyNames,
				TextureRole.Emission => EmissionTexturePropertyNames,
				_ => NoTexturePropertyNames
			};
		}

		public static Texture2D GetTexture(Material material, TextureRole role)
		{
			if (material == null) return null;

			var propertyNames = GetTexturePropertyNames(role);
			for (int i = 0; i < propertyNames.Length; i++)
			{
				var propertyName = propertyNames[i];
				if (!material.HasProperty(propertyName)) continue;

				var texture = material.GetTexture(propertyName) as Texture2D;
				if (texture != null) return texture;
			}

			return null;
		}

		public static bool SetTexture(Material material, TextureRole role, Texture2D texture)
		{
			if (material == null || texture == null) return false;

			var propertyNames = GetTexturePropertyNames(role);
			for (int i = 0; i < propertyNames.Length; i++)
			{
				var propertyName = propertyNames[i];
				if (!material.HasProperty(propertyName)) continue;

				material.SetTexture(propertyName, texture);
				EnableTextureKeyword(material, role);
				EnsureEmissionHasVisibleColor(material, role);
				return true;
			}

			return false;
		}

		private static bool IsUniversalPipeline(RenderPipelineAsset pipelineAsset)
		{
			for (var type = pipelineAsset?.GetType(); type != null; type = type.BaseType)
			{
				if (type.FullName == UniversalPipelineAssetTypeName) return true;
			}

			return false;
		}

		private static void EnableTextureKeyword(Material material, TextureRole role)
		{
			var keyword = role switch
			{
				TextureRole.Metallic => IsUniversalShader(material.shader)
					? "_METALLICSPECGLOSSMAP"
					: "_METALLICGLOSSMAP",
				TextureRole.Normal => "_NORMALMAP",
				TextureRole.Height => "_PARALLAXMAP",
				TextureRole.Occlusion => "_OCCLUSIONMAP",
				TextureRole.Emission => "_EMISSION",
				_ => null
			};

			if (!string.IsNullOrEmpty(keyword)) material.EnableKeyword(keyword);
		}

		private static void EnsureEmissionHasVisibleColor(Material material, TextureRole role)
		{
			const string emissionColorPropertyName = "_EmissionColor";

			if (role != TextureRole.Emission || !material.HasProperty(emissionColorPropertyName)) return;
			if (material.GetColor(emissionColorPropertyName).maxColorComponent > 0f) return;

			material.SetColor(emissionColorPropertyName, Color.white);
		}

		private static bool IsUniversalShader(Shader shader)
		{
			return shader != null && shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal);
		}
	}
}
