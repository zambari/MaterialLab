namespace MaterialLab.Editor
{
	using System;
	using System.Collections.Generic;
	using System.IO;
	using System.Linq;

	using UnityEditor;

	using UnityEngine;

	/// <summary>
	/// Utility for matching a set of textures to common PBR texture roles based on name patterns.
	/// Designed for "in the wild" naming from DCCs, scan libraries, etc.
	/// </summary>
	public readonly struct TextureAssetMatcher
	{
		public Texture2D Main { get; }

		public Texture2D Albedo { get; }

		public Texture2D Metallic { get; }

		public Texture2D Roughness { get; }

		public Texture2D Smoothness { get; }

		public Texture2D Specular { get; }

		public Texture2D Normal { get; }

		public Texture2D Height { get; }

		public Texture2D Occlusion { get; }

		public Texture2D Emission { get; }

		public string SuggestedMaterialName
		{
			get
			{
				var primary = Albedo ?? Main;
				if (primary == null) return "Material";

				var path = AssetDatabase.GetAssetPath(primary);
				if (!string.IsNullOrWhiteSpace(path))
				{
					var file = Path.GetFileNameWithoutExtension(path);
					if (!string.IsNullOrWhiteSpace(file)) return file;
				}

				return string.IsNullOrWhiteSpace(primary.name) ? "Material" : primary.name;
			}
		}

		/// <summary>
		/// Builds a matcher from a set of loose textures, using filename heuristics
		/// to guess their roles.
		/// </summary>
		public TextureAssetMatcher(IEnumerable<Texture2D> textures)
		{
			var list = textures?
					   .Where(t => t != null)
					   .Distinct()
					   .ToList()
					   ?? new List<Texture2D>();

			static string GetName(Texture2D t) => t?.name?.ToLowerInvariant() ?? string.Empty;

			static bool ContainsAny(string name, params string[] patterns)
			{
				foreach (var p in patterns)
				{
					if (name.Contains(p)) return true;
				}

				return false;
			}

			Texture2D FindAndRemove(Func<string, bool> predicate)
			{
				for (int i = 0; i < list.Count; i++)
				{
					var tex = list[i];
					if (predicate(GetName(tex)))
					{
						list.RemoveAt(i);
						return tex;
					}
				}

				return null;
			}

			Texture2D Find(Func<string, bool> predicate)
			{
				foreach (var tex in list)
				{
					if (predicate(GetName(tex))) return tex;
				}

				return null;
			}

			// Typical wild naming heuristics.

			var metallic = FindAndRemove(n =>
											 ContainsAny(
												 n,
												 "metallic",
												 "metalness",
												 "metalness",
												 "metal"));

			var roughness = FindAndRemove(
				n =>
					n.Contains("roughness") ||
					n.Contains("rough"));

			// Smoothness: native smoothness names OR gloss-style names.
			var smoothness = FindAndRemove(
				n =>
					n.Contains("smoothness") ||
					n.Contains("smooth") ||
					n.Contains("smo") ||
					n.Contains("glossiness") ||
					n.Contains("gloss") ||
					n.Contains("gls"));

			var specular = FindAndRemove(n =>
											 ContainsAny(
												 n,
												 "specular",
												 "spec",
												 "spc",
												 "_spec"));

			var normal = FindAndRemove(n =>
								  ContainsAny(
									  n,
									  "normal",
									  "norm",
									  "_nrm"));

			var height = FindAndRemove(n =>
								  ContainsAny(
									  n,
									  "height",
									  "hgt",
									  "displacement",
									  "displace",
									  "disp",
									  "parallax",
									  "bump"));

			var occlusion = FindAndRemove(n =>
									ContainsAny(
										n,
										"ambientocclusion",
										" occlusion",
										"_ao",
										"-ao",
										"ao_",
										"ao-",
										"_occ",
										" occ"));

			var emission = FindAndRemove(n =>
								   ContainsAny(
									   n,
									   "emission",
									   "emissive",
									   "emiss",
									   "emit",
									   "glow",
									   "_em",
									   "selfillum"));

			var albedo = FindAndRemove(n =>
								  ContainsAny(
									  n,
									  "albedo",
									  "basecolor",
									  "base_color",
									  "base-color",
									  "base color",
									  "diffuse"));

			// Fallback: pick something that isn't obviously a non-color data map.
			var main = albedo
					   ?? list.FirstOrDefault(
						   t =>
						   {
							   var n = GetName(t);
							   return t != metallic &&
									  t != roughness &&
									  t != smoothness &&
									  t != specular &&
									  t != normal &&
									  t != height &&
									  t != occlusion &&
									  t != emission &&
									  !ContainsAny(n, "normal", "nrm", "height", "bump", "ao", "occlusion");
						   })
					   ?? list.FirstOrDefault();

			Main = main;
			Albedo = albedo;
			Metallic = metallic;
			Roughness = roughness;
			Smoothness = smoothness;
			Specular = specular;
			Normal = normal;
			Height = height;
			Occlusion = occlusion;
			Emission = emission;
		}

		/// <summary>
		/// Builds a matcher from a material, using shader property names to infer roles.
		/// This is deterministic and does not rely on filename patterns.
		/// </summary>
		public TextureAssetMatcher(Material material)
		{
			if (material == null)
			{
				Main = null;
				Albedo = null;
				Metallic = null;
				Roughness = null;
				Smoothness = null;
				Specular = null;
				Normal = null;
				Height = null;
				Occlusion = null;
				Emission = null;
				return;
			}

			var albedo = MaterialShaderConventions.GetTexture(material, TextureRole.Albedo);
			var metallic = MaterialShaderConventions.GetTexture(material, TextureRole.Metallic);
			var normal = MaterialShaderConventions.GetTexture(material, TextureRole.Normal);
			var height = MaterialShaderConventions.GetTexture(material, TextureRole.Height);
			var occlusion = MaterialShaderConventions.GetTexture(material, TextureRole.Occlusion);
			var emission = MaterialShaderConventions.GetTexture(material, TextureRole.Emission);

			// Many shaders don't expose roughness/smoothness/specular as separate textures,
			// so we only assign them when we find explicit maps.
			Texture2D specular = MaterialShaderConventions.GetTexture(material, TextureRole.Specular);
			Texture2D smoothness = null; // could be derived from metallic alpha etc., but we keep it simple for now.
			Texture2D roughness = null;

			var main = albedo ?? MaterialShaderConventions.GetTexture(material, TextureRole.Main);

			Main = main;
			Albedo = albedo;
			Metallic = metallic;
			Roughness = roughness;
			Smoothness = smoothness;
			Specular = specular;
			Normal = normal;
			Height = height;
			Occlusion = occlusion;
			Emission = emission;
		}

		public Texture2D GetTextureByRole(TextureRole role)
		{
			return role switch
			{
				TextureRole.Main => Main,
				TextureRole.Albedo => Albedo,
				TextureRole.Metallic => Metallic,
				TextureRole.Roughness => Roughness,
				TextureRole.Smoothness => Smoothness,
				TextureRole.Specular => Specular,
				TextureRole.Normal => Normal,
				TextureRole.Height => Height,
				TextureRole.Occlusion => Occlusion,
				TextureRole.Emission => Emission,
				_ => null
			};
		}

		public List<TextureRole> GetRecognizedTextures()
		{
			var result = new List<TextureRole>(11);

			void AddIfNotNull(TextureRole role, Texture2D tex)
			{
				if (tex != null) result.Add(role);
			}

			AddIfNotNull(TextureRole.Main, Main);
			AddIfNotNull(TextureRole.Albedo, Albedo);
			AddIfNotNull(TextureRole.Metallic, Metallic);
			AddIfNotNull(TextureRole.Roughness, Roughness);
			AddIfNotNull(TextureRole.Smoothness, Smoothness);
			AddIfNotNull(TextureRole.Specular, Specular);
			AddIfNotNull(TextureRole.Normal, Normal);
			AddIfNotNull(TextureRole.Height, Height);
			AddIfNotNull(TextureRole.Occlusion, Occlusion);
			AddIfNotNull(TextureRole.Emission, Emission);

			return result;
		}
	}
}
