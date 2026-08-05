namespace MaterialLab.Editor
{
	using System.Collections.Generic;
	using System.IO;

	using MaterialLab.Tabs;

	using UnityEditor;

	using UnityEngine;
	using UnityEngine.UIElements;

	/// <summary>
	/// Edits an existing metallic/gloss map (metallic in RGB, smoothness in alpha)
	/// and shows the result on the live mesh while it is being tweaked.
	/// <para>
	/// This tab does not create maps - that is the combiner's job. It picks one up from
	/// a texture asset, a material's metallic slot, or a renderer's material, takes it
	/// apart into two editable channels, previews the recombined result through a
	/// <see cref="MetallicPreviewSession"/> without touching any asset, and only writes
	/// to disk when the user commits.
	/// </para>
	/// While editing, the preview runs at the reduced resolution the
	/// <see cref="TextureAdjustElement"/>s already work at, and is recomputed on a timer
	/// rather than per control change, so dragging a slider stays responsive. Full
	/// resolution is processed twice only: on "Push full resolution" and on commit.
	/// </summary>
	public class MetallicEditTab : BaseLabTab
	{
		private const int ElementWidth = 150;

		/// <summary>How often a dirty preview is rebuilt. Low enough to feel live, high enough to coalesce a slider drag.</summary>
		private const long PreviewIntervalMs = 120;

		private readonly VisualElement content;
		private readonly List<string> createdFiles = new();

		private List<MetallicTarget> targets = new();
		private int targetIndex;

		private MetallicPreviewSession session;
		private TextureAdjustElement metallicAdjust;
		private TextureAdjustElement smoothnessAdjust;
		private TexturePreview combinedPreview;
		private Toggle livePreviewToggle;
		private Toggle repointToggle;
		private Label previewStatusLabel;

		private Texture2D workingMetallic;
		private Texture2D workingSmoothness;
		private Texture2D proxyCombined;
		private Texture2D fullResolutionPreview;

		// Containers we refill in place, so a fork does not force a full rebuild that
		// would throw away the adjust controls' current positions.
		private VisualElement targetSelectorContainer;
		private VisualElement forkSection;

		// A material fork outlives an edit: the copy is a real asset and the renderer
		// assignment is a real scene change, both of which are the point. We keep hold of
		// the pair so the A/B swap stays available until the selection moves elsewhere.
		private Renderer forkRenderer;
		private int forkMaterialIndex = -1;
		private Material forkOriginalMaterial;
		private Material forkVariantMaterial;

		private bool editing;
		private bool previewDirty;

		/// <inheritdoc />
		public MetallicEditTab() : base("Metallic Edit")
		{
			content = new VisualElement();
			Add(content);

			schedule.Execute(TickPreview).Every(PreviewIntervalMs);
		}

		/// <inheritdoc />
		public override string Name => "Metallic Edit";

		private MetallicTarget CurrentTarget =>
			targetIndex >= 0 && targetIndex < targets.Count ? targets[targetIndex] : default;

		/// <inheritdoc />
		public override void OnTabLeft()
		{
			EndEditing();
			base.OnTabLeft();
		}

		/// <inheritdoc />
		protected override void OnSelectionChanged()
		{
			// Any selection change ends the edit and drops the preview. Use the
			// SelectionLock toggle above to keep editing while clicking elsewhere.
			EndEditing();

			targets = MetallicTarget.Resolve();
			targetIndex = 0;
			RepaintContent();
		}

		private void RepaintContent()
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

			if (targets.Count == 0)
			{
				content.Add(
					new LabelInfo(
						"Select one of:\n" +
						"  • a metallic/gloss texture asset (metallic in RGB, smoothness in alpha)\n" +
						"  • a material that has a metallic map\n" +
						"  • a GameObject whose renderer uses such a material\n\n" +
						"To build a metallic/gloss map from separate metallic + roughness textures, use the Texture Combiner tab."));
				return;
			}

			targetSelectorContainer = new VisualElement();
			content.Add(targetSelectorContainer);
			RefreshTargetSelector();

			var target = CurrentTarget;
			if (!target.IsValid)
			{
				content.Add(new Label("Selected target has no usable metallic map."));
				return;
			}

			if (editing) BuildEditor(target);
			else BuildIdle(target);
		}

		private void RefreshTargetSelector()
		{
			if (targetSelectorContainer == null) return;

			targetSelectorContainer.Clear();

			if (targets.Count == 1)
			{
				targetSelectorContainer.Add(new LabelInfo(targets[0].Describe()));
				return;
			}

			var choices = new List<string>(targets.Count);
			foreach (var target in targets) choices.Add(target.Describe());

			var dropdown = new DropdownField("Source", choices, Mathf.Clamp(targetIndex, 0, choices.Count - 1));
			dropdown.RegisterValueChangedCallback(evt =>
												  {
													  var index = choices.IndexOf(evt.newValue);
													  if (index < 0 || index == targetIndex) return;

													  EndEditing();
													  targetIndex = index;
													  RepaintContent();
												  });
			dropdown.SetEnabled(!editing);
			targetSelectorContainer.Add(dropdown);
		}

		private void BuildIdle(MetallicTarget target)
		{
			var texture = target.Texture;

			content.Add(new Label($"{texture.name} — {texture.width}×{texture.height} {texture.format}"));

			if (!SourceHasAlpha(texture))
			{
				content.Add(
					new LabelInfo(
						"This texture has no alpha channel, so smoothness will read as fully smooth. " +
						"You can still edit the metallic channel."));
			}

			var previewRow = new VisualElement { style = { flexDirection = FlexDirection.Row } };
			previewRow.Add(new TexturePreview(texture));
			previewRow.AddBorder();
			content.Add(previewRow);

			content.Add(
				new Button(() => EditorGUIUtility.PingObject(texture))
				{
					text = "Locate",
					style = { width = ElementWidth }
				});

			if (!texture.isReadable)
			{
				content.Add(
					new LabelInfo(
						"The map has to be readable before it can be taken apart. " +
						"Fix changes this texture's import settings (Read/Write on, uncompressed)."));

				var gate = new TextureReadableGateElement(texture);
				gate.OnTextureFixed = _ =>
									  {
										  // The asset was reimported, so the references we hold may be stale.
										  targets = MetallicTarget.Resolve();
										  targetIndex = Mathf.Clamp(targetIndex, 0, Mathf.Max(0, targets.Count - 1));
										  if (CurrentTarget.IsValid && CurrentTarget.Texture.isReadable) BeginEditing();
										  else RepaintContent();
									  };
				content.Add(gate);
				return;
			}

			forkSection = new VisualElement();
			content.Add(forkSection);
			RefreshForkSection();

			content.Add(new Button(BeginEditing) { text = "Begin live edit", style = { width = 200 } });
			content.Add(new LabelInfo(MetallicPreviewSession.DescribeMechanism(target.Kind)));
		}

		/// <summary>
		/// Offers the material fork for renderer targets, and once one exists, the A/B swap
		/// between the untouched original and the variant.
		/// </summary>
		private void RefreshForkSection()
		{
			if (forkSection == null) return;

			forkSection.Clear();

			var target = CurrentTarget;
			if (target.Kind != MetallicSourceKind.Renderer) return;

			if (!HasForkFor(target))
			{
				forkSection.Add(
					new Button(ForkMaterialForRenderer)
					{
						text = "Duplicate material for this renderer",
						tooltip = "Copy this material to a new asset and assign the copy to this renderer slot only. " +
								  "Commit then writes to the copy, leaving the original material untouched.",
						style = { width = 260 }
					});
				return;
			}

			bool variantActive = forkRenderer.sharedMaterials[forkMaterialIndex] == forkVariantMaterial;
			forkSection.Add(
				new Label($"A/B — showing {(variantActive ? "variant" : "original")}")
				{
					style = { unityFontStyleAndWeight = FontStyle.Bold }
				});
			forkSection.Add(
				new LabelInfo(
					$"original: {forkOriginalMaterial.name}    variant: {forkVariantMaterial.name}\n" +
					"Swapping ends the current edit and turns the live preview off, so you are comparing the materials themselves."));

			var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
			var originalButton = new Button(() => ShowForkSide(false)) { text = "Show original", style = { width = ElementWidth } };
			var variantButton = new Button(() => ShowForkSide(true)) { text = "Show variant", style = { width = ElementWidth } };
			originalButton.SetEnabled(variantActive);
			variantButton.SetEnabled(!variantActive);
			row.Add(originalButton);
			row.Add(variantButton);
			forkSection.Add(row);
			forkSection.AddBorder();
		}

		private bool HasForkFor(MetallicTarget target)
		{
			return forkVariantMaterial != null &&
				   forkOriginalMaterial != null &&
				   forkRenderer != null &&
				   forkRenderer == target.Renderer &&
				   forkMaterialIndex == target.MaterialIndex;
		}

		private void ForkMaterialForRenderer()
		{
			var target = CurrentTarget;
			if (target.Kind != MetallicSourceKind.Renderer) return;

			var original = target.Material;
			var variant = MaterialForkHelper.ForkToRenderer(target.Renderer, target.MaterialIndex, createdFiles);
			if (variant == null)
			{
				Debug.LogWarning($"[{nameof(MetallicEditTab)}] Could not duplicate the material for this renderer.");
				return;
			}

			forkRenderer = target.Renderer;
			forkMaterialIndex = target.MaterialIndex;
			forkOriginalMaterial = original;
			forkVariantMaterial = variant;

			// The copy is property-for-property identical, so it holds the same map: an
			// in-progress edit stays valid and only the material behind it changes.
			targets[targetIndex] = MetallicTarget.FromRenderer(
				target.Renderer,
				target.MaterialIndex,
				variant,
				target.PropertyName,
				target.Texture);

			if (editing)
			{
				session?.Revert();
				session = new MetallicPreviewSession(targets[targetIndex]);
				previewDirty = true;
				if (repointToggle != null)
					repointToggle.tooltip = $"After saving, set {variant.name}.{target.PropertyName} to the new texture asset.";

				RefreshTargetSelector();
				RefreshForkSection();
			}
			else
			{
				RepaintContent();
			}

			EditorGUIUtility.PingObject(variant);
		}

		private void ShowForkSide(bool variant)
		{
			var material = variant ? forkVariantMaterial : forkOriginalMaterial;
			if (material == null || forkRenderer == null) return;

			// The two materials may point at different maps by now, which is the whole
			// point of the comparison - so end the edit rather than carry stale channels over.
			EndEditing();
			MaterialForkHelper.AssignToRenderer(forkRenderer, forkMaterialIndex, material);

			targets = MetallicTarget.Resolve();
			targetIndex = Mathf.Clamp(targetIndex, 0, Mathf.Max(0, targets.Count - 1));
			RepaintContent();
		}

		private void BeginEditing()
		{
			var target = CurrentTarget;
			if (!target.IsValid || !target.Texture.isReadable) return;

			var (metallic, smoothness) = MetallicGlossCompose.Split(target.Texture);
			if (metallic == null || smoothness == null) return;

			metallic.hideFlags = HideFlags.DontSave;
			smoothness.hideFlags = HideFlags.DontSave;

			workingMetallic = metallic;
			workingSmoothness = smoothness;
			session = new MetallicPreviewSession(target);
			editing = true;
			previewDirty = true;

			RepaintContent();
		}

		private void BuildEditor(MetallicTarget target)
		{
			// persistControls: false - this view pushes its result onto the scene as soon as
			// it opens, so it must start neutral rather than re-applying last session's sliders.
			metallicAdjust = new TextureAdjustElement(workingMetallic, "Metallic (RGB)", false);
			smoothnessAdjust = new TextureAdjustElement(workingSmoothness, "Smoothness (Alpha)", false);
			metallicAdjust.OnUserChange += MarkPreviewDirty;
			smoothnessAdjust.OnUserChange += MarkPreviewDirty;

			livePreviewToggle = new Toggle("Live preview on target")
			{
				value = session.CanPreview,
				tooltip = "Show the edited map on the scene target while tweaking. Nothing is written to disk."
			};
			livePreviewToggle.SetEnabled(session.CanPreview);
			livePreviewToggle.RegisterValueChangedCallback(evt =>
														   {
															   if (!evt.newValue) session.Revert();
															   MarkPreviewDirty();
														   });

			var resultColumn = new VisualElement();
			resultColumn.Add(new Label("Combined result (preview resolution)"));
			combinedPreview = new TexturePreview(target.Texture);
			resultColumn.Add(combinedPreview);
			resultColumn.AddBorder();

			previewStatusLabel = new LabelInfo(session.PreviewMechanismDescription);

			content.Add(livePreviewToggle);
			content.Add(previewStatusLabel);
			content.Add(resultColumn);
			content.Add(metallicAdjust);
			content.Add(smoothnessAdjust);
			content.Add(new Separator());

			content.Add(
				new Button(PushFullResolution)
				{
					text = "Push full resolution",
					tooltip = "Process the full-resolution map once and show that on the target, to check the result before committing.",
					style = { width = 200 }
				});

			content.Add(new Separator());
			content.Add(new Label("Commit") { style = { unityFontStyleAndWeight = FontStyle.Bold } });

			forkSection = new VisualElement();
			content.Add(forkSection);
			RefreshForkSection();

			if (target.Material != null)
			{
				repointToggle = new Toggle("Re-point material to the new map")
				{
					value = true,
					tooltip = $"After saving, set {target.Material.name}.{target.PropertyName} to the new texture asset."
				};
				content.Add(repointToggle);
			}
			else
			{
				repointToggle = null;
			}

			var commitRow = new VisualElement { style = { flexDirection = FlexDirection.Row } };
			commitRow.Add(
				new Button(() => Commit(inPlace: false))
				{
					text = "Save as new",
					tooltip = "Write a timestamped copy next to the source. The source asset is left untouched.",
					style = { width = ElementWidth }
				});
			commitRow.Add(
				new Button(() => Commit(inPlace: true))
				{
					text = "Save in place",
					tooltip = "Overwrite the source texture asset. No backup is kept.",
					style = { width = ElementWidth }
				});
			content.Add(commitRow);

			content.Add(
				new Button(SplitToTwoAssets)
				{
					text = "Split to two textures (_metallic, _smoothness)",
					tooltip = "Write the two edited channels out as separate assets instead of one packed map."
				});

			content.Add(new Separator());
			content.Add(
				new Button(() =>
						   {
							   EndEditing();
							   RepaintContent();
						   })
				{
					text = "Discard & stop preview",
					style = { width = 200 }
				});
		}

		private void MarkPreviewDirty() => previewDirty = true;

		private void TickPreview()
		{
			if (!editing || !previewDirty) return;

			previewDirty = false;
			RefreshCombinedPreview();
		}

		private void RefreshCombinedPreview()
		{
			if (metallicAdjust == null || smoothnessAdjust == null) return;

			proxyCombined = MetallicGlossCompose.Combine(
				metallicAdjust.ProcessedPreviewTexture,
				smoothnessAdjust.ProcessedPreviewTexture,
				proxyCombined);
			if (proxyCombined == null) return;

			if (combinedPreview != null) combinedPreview.Texture = proxyCombined;

			if (livePreviewToggle != null && livePreviewToggle.value) session.Apply(proxyCombined);
			else session.Revert();
		}

		/// <summary>Processes the full-resolution map once and previews that, so the proxy's softness is not mistaken for the result.</summary>
		private void PushFullResolution()
		{
			if (session == null || !session.CanPreview) return;

			var full = BuildFullResolutionResult();
			if (full == null) return;

			full.hideFlags = HideFlags.DontSave;

			// Revert before dropping the previous full-res texture so the target is never
			// left holding a destroyed reference.
			session.Revert();
			DestroyTemporary(ref fullResolutionPreview);
			fullResolutionPreview = full;

			session.Apply(full);
			if (livePreviewToggle != null) livePreviewToggle.SetValueWithoutNotify(true);
			if (previewStatusLabel != null)
				previewStatusLabel.text = "Showing full-resolution result. Any further tweak drops back to the preview-resolution proxy.";
		}

		private Texture2D BuildFullResolutionResult()
		{
			var metallic = metallicAdjust?.ProcessedTexture;
			var smoothness = smoothnessAdjust?.ProcessedTexture;
			if (metallic == null || smoothness == null) return null;

			return MetallicGlossCompose.Combine(metallic, smoothness);
		}

		private void Commit(bool inPlace)
		{
			var target = CurrentTarget;
			if (!target.IsValid) return;

			var full = BuildFullResolutionResult();
			if (full == null)
			{
				Debug.LogWarning($"[{nameof(MetallicEditTab)}] Nothing to commit: channel processing produced no result.");
				return;
			}

			// Stop showing the in-memory texture before anything touches the AssetDatabase,
			// so a save can never observe the target pointing at a texture that has no asset.
			session.Revert();

			try
			{
				if (inPlace)
				{
					TextureSaveHelper.SaveInPlace(target.Texture, full);
					Debug.Log($"[{nameof(MetallicEditTab)}] Overwrote {AssetDatabase.GetAssetPath(target.Texture)}.");
				}
				else
				{
					var saved = TextureSaveHelper.SaveAsNew(
						target.Texture,
						full,
						"metallic_" + MaterialLabFileUtils.GetTimestampSuffix(),
						createdFiles);
					if (saved == null) return;

					if (repointToggle?.value == true) session.CommitTextureToTarget(saved);

					EditorGUIUtility.PingObject(saved);
					if (target.Kind == MetallicSourceKind.TextureAsset) Selection.activeObject = saved;
				}
			}
			finally
			{
				Object.DestroyImmediate(full);
				EndEditing();
				RepaintContent();
			}
		}

		private void SplitToTwoAssets()
		{
			var target = CurrentTarget;
			var metallic = metallicAdjust?.ProcessedTexture;
			var smoothness = smoothnessAdjust?.ProcessedTexture;
			if (!target.IsValid || metallic == null || smoothness == null) return;

			session.Revert();

			var (metallicAsset, smoothnessAsset) = TextureSaveHelper.SaveAsTwoAssets(
				target.Texture,
				metallic,
				smoothness,
				createdFiles);
			if (metallicAsset != null) EditorGUIUtility.PingObject(metallicAsset);

			EndEditing();
			RepaintContent();
		}

		private void EndEditing()
		{
			editing = false;
			previewDirty = false;

			// Drop the UI before the textures it draws are destroyed, so a repaint
			// landing in between cannot hit a destroyed Texture2D.
			content?.Clear();
			targetSelectorContainer = null;
			forkSection = null;

			session?.Revert();
			session = null;

			if (metallicAdjust != null) metallicAdjust.OnUserChange -= MarkPreviewDirty;
			if (smoothnessAdjust != null) smoothnessAdjust.OnUserChange -= MarkPreviewDirty;
			metallicAdjust = null;
			smoothnessAdjust = null;
			combinedPreview = null;
			livePreviewToggle = null;
			repointToggle = null;
			previewStatusLabel = null;

			DestroyTemporary(ref proxyCombined);
			DestroyTemporary(ref fullResolutionPreview);
			DestroyTemporary(ref workingMetallic);
			DestroyTemporary(ref workingSmoothness);
		}

		private static void DestroyTemporary(ref Texture2D texture)
		{
			if (texture == null) return;

			Object.DestroyImmediate(texture);
			texture = null;
		}

		private static bool SourceHasAlpha(Texture2D texture)
		{
			var path = AssetDatabase.GetAssetPath(texture);
			if (string.IsNullOrEmpty(path)) return true;

			// Unknown provenance: assume alpha rather than nag about it.
			if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return true;

			return importer.DoesSourceTextureHaveAlpha();
		}

		private void DeleteFilesCreatedInThisSession()
		{
			// A forked material may be one of the files about to go, and it is assigned to a
			// renderer. Put the original back first so deleting cannot leave an empty slot.
			if (forkVariantMaterial != null && forkOriginalMaterial != null && forkRenderer != null)
				MaterialForkHelper.AssignToRenderer(forkRenderer, forkMaterialIndex, forkOriginalMaterial);

			ClearFork();

			foreach (var path in createdFiles)
			{
				if (Path.GetExtension(path) != ".meta") Debug.Log($"Deleting {path}");
				File.Delete(path);
			}

			createdFiles.Clear();
			AssetDatabase.Refresh();
			OnSelectionChanged();
		}

		private void ClearFork()
		{
			forkRenderer = null;
			forkMaterialIndex = -1;
			forkOriginalMaterial = null;
			forkVariantMaterial = null;
		}
	}
}
