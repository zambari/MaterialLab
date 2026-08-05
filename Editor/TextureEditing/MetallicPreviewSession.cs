namespace MaterialLab.Editor
{
	using System.Collections.Generic;

	using UnityEditor;
	using UnityEditor.SceneManagement;

	using UnityEngine;

	/// <summary>
	/// Shows an in-memory metallic/gloss map on a live target without writing anything
	/// to disk, and can always put the original back.
	/// <para>
	/// Two mechanisms, picked by target kind:
	/// - Renderer: a <see cref="MaterialPropertyBlock"/> override. Property blocks are
	///   per-renderer runtime state and are never serialised into the scene, so saving
	///   the scene mid-edit cannot bake in a reference to a texture that only exists in
	///   memory. This is the safe path and the reason a renderer is the preferred target.
	/// - Material asset: the slot on the shared material is set directly, because there
	///   is nowhere else to put it - every renderer using that material has to see it.
	///   <see cref="EditorUtility.SetDirty"/> is deliberately NOT called, so an otherwise
	///   clean material is not written out; on top of that
	///   <see cref="MetallicPreviewGuard"/> reverts before any asset save.
	/// </para>
	/// A texture asset on its own has no live target, so it previews in the window only.
	/// </summary>
	public class MetallicPreviewSession
	{
		private static readonly List<MetallicPreviewSession> ActiveSessions = new();

		private readonly MaterialPropertyBlock originalBlock = new();

		private bool hadOriginalBlock;
		private Texture2D originalMaterialTexture;

		public MetallicPreviewSession(MetallicTarget target)
		{
			Target = target;
		}

		public MetallicTarget Target { get; }

		/// <summary>True while the target is showing our in-memory texture instead of its own.</summary>
		public bool IsPreviewActive { get; private set; }

		/// <summary>False for a bare texture asset: there is nothing in the scene to preview on.</summary>
		public bool CanPreview =>
			(Target.Kind == MetallicSourceKind.Renderer && Target.Renderer != null) ||
			(Target.Kind == MetallicSourceKind.Material && Target.Material != null);

		/// <summary>Human-readable note about where the preview is applied and how it is undone.</summary>
		public string PreviewMechanismDescription => DescribeMechanism(Target.Kind);

		public static string DescribeMechanism(MetallicSourceKind kind)
		{
			switch (kind)
			{
				case MetallicSourceKind.Renderer:
					return "Preview via MaterialPropertyBlock on this renderer only. " +
						   "Property blocks are not saved into the scene, so this cannot leak into an asset.";
				case MetallicSourceKind.Material:
					return "Preview writes to the shared material's slot in memory (every user of the material sees it). " +
						   "The material is not marked dirty and the preview is reverted before any asset save.";
				default:
					return "No live target - preview is shown in this window only. " +
						   "Select the material or the renderer that uses this map to see it in the scene.";
			}
		}

		/// <summary>Puts every live preview back. Called by the guard on reload, play mode and save.</summary>
		public static void RevertAll()
		{
			for (int i = ActiveSessions.Count - 1; i >= 0; i--)
				ActiveSessions[i].Revert();
		}

		public void Apply(Texture2D previewTexture)
		{
			if (previewTexture == null || !CanPreview) return;

			switch (Target.Kind)
			{
				case MetallicSourceKind.Renderer:
					if (!IsPreviewActive)
					{
						Target.Renderer.GetPropertyBlock(originalBlock, Target.MaterialIndex);
						hadOriginalBlock = !originalBlock.isEmpty;
					}

					var block = new MaterialPropertyBlock();
					Target.Renderer.GetPropertyBlock(block, Target.MaterialIndex);
					block.SetTexture(Target.PropertyName, previewTexture);
					Target.Renderer.SetPropertyBlock(block, Target.MaterialIndex);
					break;

				case MetallicSourceKind.Material:
					if (!IsPreviewActive)
						originalMaterialTexture = Target.Material.GetTexture(Target.PropertyName) as Texture2D;

					Target.Material.SetTexture(Target.PropertyName, previewTexture);
					break;

				default:
					return;
			}

			if (!IsPreviewActive)
			{
				IsPreviewActive = true;
				ActiveSessions.Add(this);
			}

			SceneView.RepaintAll();
		}

		public void Revert()
		{
			if (!IsPreviewActive) return;

			IsPreviewActive = false;
			ActiveSessions.Remove(this);

			switch (Target.Kind)
			{
				case MetallicSourceKind.Renderer:
					if (Target.Renderer != null)
					{
						if (hadOriginalBlock) Target.Renderer.SetPropertyBlock(originalBlock, Target.MaterialIndex);
						else Target.Renderer.SetPropertyBlock(null, Target.MaterialIndex);
					}

					break;

				case MetallicSourceKind.Material:
					if (Target.Material != null)
						Target.Material.SetTexture(Target.PropertyName, originalMaterialTexture);
					break;
			}

			SceneView.RepaintAll();
		}

		/// <summary>
		/// Points the target's metallic slot at a saved asset. This is the one call in
		/// this class that is meant to stick, so it does record undo and set dirty.
		/// No-op for a bare texture asset, which has no material to re-point.
		/// </summary>
		public void CommitTextureToTarget(Texture2D savedAsset)
		{
			if (savedAsset == null || Target.Material == null || string.IsNullOrEmpty(Target.PropertyName)) return;
			if (!Target.Material.HasProperty(Target.PropertyName)) return;
			if (Target.Material.GetTexture(Target.PropertyName) == savedAsset) return;

			Undo.RecordObject(Target.Material, "Assign Metallic Map");
			Target.Material.SetTexture(Target.PropertyName, savedAsset);
			EditorUtility.SetDirty(Target.Material);
			AssetDatabase.SaveAssets();
		}
	}

	/// <summary>
	/// Drops every live preview at the moments where leaving one in place could either
	/// be serialised or silently survive into a state the user did not ask for.
	/// </summary>
	[InitializeOnLoad]
	internal static class MetallicPreviewGuard
	{
		static MetallicPreviewGuard()
		{
			AssemblyReloadEvents.beforeAssemblyReload += MetallicPreviewSession.RevertAll;
			EditorSceneManager.sceneSaving += (_, __) => MetallicPreviewSession.RevertAll();
			EditorApplication.playModeStateChanged += state =>
													 {
														 if (state == PlayModeStateChange.ExitingEditMode)
															 MetallicPreviewSession.RevertAll();
													 };
		}
	}

	/// <summary>Catches asset saves (Ctrl+S, AssetDatabase.SaveAssets) that the scene hooks miss.</summary>
	internal class MetallicPreviewSaveGuard : AssetModificationProcessor
	{
		private static string[] OnWillSaveAssets(string[] paths)
		{
			MetallicPreviewSession.RevertAll();
			return paths;
		}
	}
}
