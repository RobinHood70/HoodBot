namespace RobinHood70.HoodBot.Jobs.JobModels;

internal sealed class GameInfo(string baseFolder, string modFolder, string modTemplateName, string modTemplate)
{
	#region Constructors
	public GameInfo(string baseFolder, string modFolder, string modTemplateName)
		: this(
			  baseFolder,
			  modFolder,
			  modTemplateName,
			  modTemplateName.Length == 0 ? string.Empty : "{{" + modTemplateName + "}}")
	{
	}
	#endregion

	#region Static Properties
	public static GameInfo Castles { get; } = new(
		LocalConfig.BotDataSubPath(@"Castles\MonoBehaviour\"),
		LocalConfig.BotDataSubPath(@"Castles\Update\"),
		string.Empty);

	public static GameInfo Eso { get; } = new(
		LocalConfig.BotDataFolder,
		LocalConfig.BotDataFolder,
		string.Empty);

	public static GameInfo Starfield { get; } = new(
		LocalConfig.BotDataSubPath(@"Starfield\"),
		LocalConfig.BotDataSubPath(@"Starfield\ShatteredSpaceData2\SFBGS004\"),
		string.Empty);
	#endregion

	#region Public Properties
	public string BaseFolder { get; } = baseFolder;

	public string ModFolder { get; } = modFolder;

	public string ModHeader => this.ModTemplate.Length == 0
		? string.Empty
		: "{{Mod Header|" + this.ModTemplateName + "}}";

	public string ModTemplate { get; } = modTemplate;

	public string ModTemplateName { get; } = modTemplateName;
	#endregion
}