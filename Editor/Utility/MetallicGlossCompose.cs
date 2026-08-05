namespace MaterialLab.Editor
{
	using UnityEngine;

	/// <summary>
	/// The one place that defines what "a metallic/gloss map" means for MaterialLab:
	/// metallic lives in RGB, smoothness lives in alpha.
	/// Both the combiner (build one from two source maps) and the metallic editor
	/// (take one apart, tweak, put it back together) go through here so the two
	/// directions cannot drift apart.
	/// </summary>
	internal static class MetallicGlossCompose
	{
		/// <summary>
		/// Packs <paramref name="rgbSource"/>'s colour into RGB and the average of
		/// <paramref name="alphaSource"/>'s colour into alpha.
		/// Pass <paramref name="reuse"/> to write into an existing texture instead of
		/// allocating - required on the live-preview path, which runs repeatedly.
		/// Returns null when the inputs are missing or mismatched in size.
		/// </summary>
		public static Texture2D Combine(Texture2D rgbSource, Texture2D alphaSource, Texture2D reuse = null)
		{
			if (rgbSource == null || alphaSource == null) return null;
			if (rgbSource.width != alphaSource.width || rgbSource.height != alphaSource.height) return null;

			var rgbPixels = rgbSource.GetPixels();
			var alphaPixels = alphaSource.GetPixels();

			var target = GetOrCreate(reuse, rgbSource.width, rgbSource.height);
			var resultPixels = new Color[rgbPixels.Length];
			for (int i = 0; i < rgbPixels.Length; i++)
			{
				var m = rgbPixels[i];
				var g = alphaPixels[i];
				resultPixels[i] = new Color(m.r, m.g, m.b, (g.r + g.g + g.b) / 3f);
			}

			target.SetPixels(resultPixels);
			target.Apply();
			return target;
		}

		/// <summary>
		/// Splits a packed map into two opaque greyscale-able textures: the colour part
		/// (metallic) and the alpha part broadcast to RGB (smoothness), so both can be
		/// fed to a <see cref="TextureAdjustElement"/>, which only ever edits RGB.
		/// The source must be readable.
		/// </summary>
		public static (Texture2D rgb, Texture2D alpha) Split(Texture2D combined)
		{
			if (combined == null) return (null, null);

			var pixels = combined.GetPixels();
			int w = combined.width, h = combined.height;

			var rgb = new Texture2D(w, h, TextureFormat.RGBA32, false);
			var alpha = new Texture2D(w, h, TextureFormat.RGBA32, false);
			var rgbPixels = new Color[pixels.Length];
			var alphaPixels = new Color[pixels.Length];
			for (int i = 0; i < pixels.Length; i++)
			{
				var p = pixels[i];
				rgbPixels[i] = new Color(p.r, p.g, p.b, 1f);
				alphaPixels[i] = new Color(p.a, p.a, p.a, 1f);
			}

			rgb.SetPixels(rgbPixels);
			rgb.Apply();
			alpha.SetPixels(alphaPixels);
			alpha.Apply();
			return (rgb, alpha);
		}

		private static Texture2D GetOrCreate(Texture2D reuse, int width, int height)
		{
			if (reuse != null && reuse.width == width && reuse.height == height) return reuse;

			if (reuse != null) Object.DestroyImmediate(reuse);
			return new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
		}
	}
}
