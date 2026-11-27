namespace MaterialLab.Tabs
{
	using MaterialLab.Editor;

	using UnityEditor;

	using UnityEngine.UIElements;

	/// <summary>
	/// Base tab for MaterialLab features.
	/// Adds 'lock selection' toggle, and virtual OnSelectionChanged method which is connected to editor events when tab
	/// is entered, and disconnected when we leave.
	/// </summary>
	public abstract class BaseLabTab : BaseTab
	{
		protected FlickToggle lockSelectionToggle;

		protected bool isSelectionLocked => lockSelectionToggle.Value;

		public BaseLabTab(string name) : base()
		{
			this.Add(GetHeader(name));
			lockSelectionToggle = new FlickToggle("SelectionLock", false, "SelectionLock" + GetType().Name);
			lockSelectionToggle.valueChanged += (x) =>
												{
													if (!x) OnSelectionChanged();
												};
			Add(lockSelectionToggle);
		}

		protected virtual void OnSelectionChanged() { }

		private VisualElement GetHeader(string label)
		{
			var row = new VisualElement() { style = { flexDirection = FlexDirection.Row } };
			row.Add(new VisualElement() { style = { flexGrow = 1 } });
			row.Add(
				new Label(label)
				{
					style =
					{
						fontSize = 15,
						paddingBottom = 5,
						opacity = 0.5f,
						flexDirection = FlexDirection.RowReverse
					}
				});
			return row;
		}

		private void OnSelectionChangedInternal()
		{
			if (!isSelectionLocked) OnSelectionChanged();
		}

		public override void OnTabEntered()
		{
			Selection.selectionChanged += OnSelectionChangedInternal;
			OnSelectionChangedInternal();
		}

		public override void OnTabLeft()
		{
			Selection.selectionChanged -= OnSelectionChangedInternal;
		}
	}
}
