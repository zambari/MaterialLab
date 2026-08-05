namespace MaterialLab.Editor
{
	using System;

	/// <summary>
	/// Which save buttons a <see cref="TextureThreeWaySaveRow"/> should offer.
	/// Views that only ever produce new assets (e.g. the texture combiner) use
	/// <see cref="SaveAsNew"/> alone so the destructive paths are not reachable.
	/// </summary>
	[Flags]
	public enum TextureSaveOptions
	{
		SaveAsNew = 1,
		SaveWithBackup = 2,
		SaveInPlace = 4,
		All = SaveAsNew | SaveWithBackup | SaveInPlace
	}
}
