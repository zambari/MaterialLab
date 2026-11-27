namespace MaterialLab.Editor
{
	using System;
	using System.Collections.Generic;

	using MaterialLab.Tabs;
	using MaterialLab.UIExtensions;

	using UnityEngine;
	using UnityEngine.UIElements;

	/// <summary>Lists Blender installations and configures MaterialLab's Blender integration.</summary>
	public class BlenderTab : BaseLabTab
	{
		private readonly ScrollView content;

		private readonly Button openInBlenderButton;

		public BlenderTab() : base("Blender")
		{
			openInBlenderButton = new Button(PushToBlender.Execute) { text = "Edit in Blender" };
			openInBlenderButton.style.fontSize = 12;
			openInBlenderButton.style.marginTop = 6;
			openInBlenderButton.style.marginBottom = 7;
			openInBlenderButton.SetPadding(6);

			lockSelectionToggle.SetVisible(false);
			Add(openInBlenderButton);

			var refreshButton = new Button(Refresh) { text = "Refresh installed versions" };
			refreshButton.style.alignSelf = Align.FlexStart;
			Add(refreshButton);

			content = new ScrollView(ScrollViewMode.Vertical) { style = { marginTop = 8 } };
			Add(content);
		}

		public override string Name => "Blender";

		public override void OnTabEntered()
		{
			base.OnTabEntered();
			Refresh();
		}

		protected override void OnSelectionChanged()
		{
			if (openInBlenderButton == null) return;

			var canOpen = PushToBlender.CanOpenSelection();
			var opensDirectly = canOpen && PushToBlender.IsBlendFileSelected();
			openInBlenderButton.text = opensDirectly ? "Open in Blender" : "Edit in Blender";
			openInBlenderButton.tooltip = opensDirectly
				? "Open the selected Blend file in the preferred Blender version."
				: "Import the selected FBX/DAE asset into the preferred Blender version.";
			openInBlenderButton.SetEnabled(canOpen);
		}

		private void Refresh()
		{
			BlenderLocator.InvalidateCache();
			RepaintContent();
		}

		private void RepaintContent()
		{
			content.Clear();
			var installs = BlenderLocator.GetInstalls();

			if (installs.Count == 0)
			{
				content.Add(
					new LabelInfo(
						$"No Blender installations found. Searched:\n{string.Join("\n", BlenderLocator.GetSearchRoots())}"));
				return;
			}

			var choices = new List<string>(installs.Count);
			int preferredIndex = 0;
			BlenderLocator.TryGetPreferredInstall(out var preferred);

			for (int i = 0; i < installs.Count; i++)
			{
				var install = installs[i];
				choices.Add(GetDisplayName(install));
				if (string.Equals(
						install.ExecutablePath,
						preferred.ExecutablePath,
						StringComparison.OrdinalIgnoreCase))
				{
					preferredIndex = i;
				}
			}

			var preferredDropdown = new DropdownField("Use for Push To Blender", choices, preferredIndex);
			preferredDropdown.tooltip =
				"The Tools/MaterialLab/Push To Blender command opens the selected asset with this installation.";
			preferredDropdown.RegisterValueChangedCallback(evt =>
														   {
															   var selectedIndex = choices.IndexOf(evt.newValue);
															   if (selectedIndex < 0 || selectedIndex >= installs.Count)
															   {
																   return;
															   }

															   BlenderLocator.SetPreferredInstall(
																   installs[selectedIndex]);
														   });
			content.Add(preferredDropdown);

			content.Add(
				new Label("Installed versions")
				{
					style =
					{
						marginTop = 12, marginBottom = 4, unityFontStyleAndWeight = FontStyle.Bold,
					}
				});

			for (int i = 0; i < installs.Count; i++)
			{
				content.Add(CreateInstallRow(installs[i]));
			}
		}

		private static VisualElement CreateInstallRow(BlenderLocator.BlenderInstall install)
		{
			var box = new Box
			{
				style =
				{
					marginBottom = 6,
					paddingTop = 6,
					paddingBottom = 6,
					paddingLeft = 6,
					paddingRight = 6,
				}
			};

			box.Add(
				new Label($"Blender {install.VersionFolder}") { style = { unityFontStyleAndWeight = FontStyle.Bold } });

			box.Add(new Label(install.ExecutablePath) { style = { fontSize = 10, whiteSpace = WhiteSpace.Normal } });

			var updateStatus = new Label { style = { fontSize = 10 } };
			var updateButton = new Button(() =>
										  {
											  updateStatus.text = PushToBlender.UpdateFbxToolsScript(install)
												  ? $"Updated for Blender {install.VersionFolder}."
												  : "Update failed. See the Console for details.";
										  })
			{
				text = $"Update FBX tools script for {install.VersionFolder}",
				tooltip = BlenderLocator.GetUserAddonDir(install),
			};
			updateButton.style.alignSelf = Align.FlexStart;
			updateButton.style.marginTop = 5;
			box.Add(updateButton);
			box.Add(updateStatus);

			return box;
		}

		private static string GetDisplayName(BlenderLocator.BlenderInstall install)
		{
			return $"Blender {install.VersionFolder} - {install.InstallDir}";
		}
	}
}
