namespace MaterialLab.Editor
{
	using System.Collections.Generic;
	using System.Linq;

	using UnityEditor;

	using UnityEngine;

	public enum MetallicSourceKind
	{
		None,

		/// <summary>A metallic/gloss texture asset picked straight out of the project.</summary>
		TextureAsset,

		/// <summary>A material asset; the map comes from its metallic slot.</summary>
		Material,

		/// <summary>A renderer in the scene; the map comes from one of its shared materials.</summary>
		Renderer
	}

	/// <summary>
	/// One editable metallic/gloss map plus whatever it hangs off, so the editor knows
	/// where to show a live preview and what to re-point when the edit is committed.
	/// </summary>
	public readonly struct MetallicTarget
	{
		public MetallicSourceKind Kind { get; }

		/// <summary>The metallic/gloss texture asset being edited.</summary>
		public Texture2D Texture { get; }

		/// <summary>Material holding the map; null for <see cref="MetallicSourceKind.TextureAsset"/>.</summary>
		public Material Material { get; }

		/// <summary>Renderer to preview through; null unless <see cref="MetallicSourceKind.Renderer"/>.</summary>
		public Renderer Renderer { get; }

		/// <summary>Index into the renderer's shared materials; -1 unless <see cref="MetallicSourceKind.Renderer"/>.</summary>
		public int MaterialIndex { get; }

		/// <summary>Shader property the map is bound to; null for <see cref="MetallicSourceKind.TextureAsset"/>.</summary>
		public string PropertyName { get; }

		public bool IsValid => Kind != MetallicSourceKind.None && Texture != null;

		private MetallicTarget(
			MetallicSourceKind kind,
			Texture2D texture,
			Material material,
			Renderer renderer,
			int materialIndex,
			string propertyName)
		{
			Kind = kind;
			Texture = texture;
			Material = material;
			Renderer = renderer;
			MaterialIndex = materialIndex;
			PropertyName = propertyName;
		}

		public static MetallicTarget FromTexture(Texture2D texture)
		{
			return new MetallicTarget(MetallicSourceKind.TextureAsset, texture, null, null, -1, null);
		}

		public static MetallicTarget FromMaterial(Material material, string propertyName, Texture2D texture)
		{
			return new MetallicTarget(MetallicSourceKind.Material, texture, material, null, -1, propertyName);
		}

		public static MetallicTarget FromRenderer(
			Renderer renderer,
			int materialIndex,
			Material material,
			string propertyName,
			Texture2D texture)
		{
			return new MetallicTarget(MetallicSourceKind.Renderer, texture, material, renderer, materialIndex, propertyName);
		}

		public string Describe()
		{
			switch (Kind)
			{
				case MetallicSourceKind.Renderer:
					var slot = Renderer != null && Renderer.sharedMaterials.Length > 1 ? $" [{MaterialIndex}]" : string.Empty;
					return $"{Renderer?.gameObject.name}{slot} → {Material?.name} → {Texture?.name}";
				case MetallicSourceKind.Material:
					return $"{Material?.name} → {Texture?.name}";
				case MetallicSourceKind.TextureAsset:
					return Texture != null ? Texture.name : "(none)";
				default:
					return "(none)";
			}
		}

		/// <summary>
		/// Finds every metallic/gloss map reachable from the current selection.
		/// Renderers first (most specific place to preview), then material assets,
		/// then plain texture assets.
		/// </summary>
		public static List<MetallicTarget> Resolve()
		{
			var results = new List<MetallicTarget>();
			var seenTextures = new HashSet<Texture2D>();

			foreach (var renderer in Selection.objects
											  .OfType<GameObject>()
											  .SelectMany(go => go.GetComponents<Renderer>())
											  .Where(r => r != null))
			{
				var materials = renderer.sharedMaterials;
				if (materials == null) continue;

				for (int i = 0; i < materials.Length; i++)
				{
					if (!TryGetMetallicMap(materials[i], out var propertyName, out var texture)) continue;

					results.Add(FromRenderer(renderer, i, materials[i], propertyName, texture));
					seenTextures.Add(texture);
				}
			}

			foreach (var material in Selection.objects.OfType<Material>())
			{
				if (!TryGetMetallicMap(material, out var propertyName, out var texture)) continue;
				if (results.Any(t => t.Material == material && t.Texture == texture)) continue;

				results.Add(FromMaterial(material, propertyName, texture));
				seenTextures.Add(texture);
			}

			foreach (var texture in Selection.objects.OfType<Texture2D>())
			{
				if (!seenTextures.Add(texture)) continue;

				results.Add(FromTexture(texture));
			}

			return results;
		}

		private static bool TryGetMetallicMap(Material material, out string propertyName, out Texture2D texture)
		{
			propertyName = null;
			texture = null;
			if (material == null) return false;

			foreach (var candidate in MaterialShaderConventions.GetTexturePropertyNames(TextureRole.Metallic))
			{
				if (!material.HasProperty(candidate)) continue;

				if (material.GetTexture(candidate) is not Texture2D assigned) continue;

				propertyName = candidate;
				texture = assigned;
				return true;
			}

			return false;
		}
	}
}
