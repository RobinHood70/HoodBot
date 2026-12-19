namespace RobinHood70.HoodBot.Jobs;

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using RobinHood70.CommonCode;
using RobinHood70.HoodBot.Design;
using RobinHood70.HoodBot.Jobs.Design;
using RobinHood70.HoodBot.Jobs.JobModels;
using RobinHood70.HoodBot.Uesp;
using RobinHood70.Robby;
using RobinHood70.Robby.Design;
using RobinHood70.WikiCommon;

internal sealed class EsoQuests : EditJob
{
	#region Constants
	private const string QuestQuery =
	"SELECT\n" +
		"uniqueQuest.id,\n" +
		"uniqueQuest.internalId,\n" +
		"uniqueQuest.name,\n" +
		"uniqueQuest.type,\n" +
		"uniqueQuest.repeatType,\n" +
		"uniqueQuest.backgroundText,\n" +
		"uniqueQuest.objective,\n" +
		"uniqueQuest.zone,\n" +
		"location.zone locationZone,\n" +
		"uniqueQuest.level,\n" +
		"uniqueQuest.goalText,\n" +
		"uniqueQuest.confirmText,\n" +
		"uniqueQuest.declineText,\n" +
		"uniqueQuest.endDialogText,\n" +
		"uniqueQuest.endJournalText,\n" +
		"uniqueQuest.endBackgroundText\n" +
	"FROM\n" +
		"uniqueQuest INNER JOIN\n" +
		"location ON uniqueQuest.locationId = location.id\n" +
	"ORDER BY\n" +
		"uniqueQuest.name";

	private const string StageQuery =
	"SELECT\n" +
	   "questStep.id,\n" +
	   "questStep.questId,\n" +
	   "questStep.text,\n" +
	   "questStep.visibility,\n" +
	   "location.zone zone\n" +
   "FROM\n" +
	   "questStep INNER JOIN\n" +
	   "location ON questStep.locationId = location.id\n" +
   "WHERE questStep.questId IN (<questIds>)\n" +
   "ORDER BY questStep.questId, questStep.stageIndex, questStep.stepIndex";

	private const string ConditionQuery =
	"SELECT questId, questStepId, text, isFail, isComplete\n" +
	"FROM questCondition\n" +
	"WHERE questId IN (<questIds>)\n" +
	"ORDER BY questId, stepIndex, conditionIndex";

	private const string RewardsQuery =
	"SELECT questId, name, itemId, collectId, quantity, quality, type\n" +
	"FROM questReward\n" +
	"WHERE questId IN (<questIds>);";

	private const string TemplateName = "Online Quest Header";
	#endregion

	#region Static Fields
	private static readonly Dictionary<int, string> QuestTypes = new()
	{
		[0] = string.Empty, // "None"
		[1] = "Group",
		[2] = "Main",
		[3] = "Guild",
		[4] = "Crafting",
		[5] = "Dungeon",
		[6] = "Raid",
		[7] = "PVP",
		[8] = "Class",
		[9] = "QA Test",
		[10] = "PVP Group",
		[11] = "PVP Grand",
		[12] = "Holiday Event",
		[13] = "Battleground",
		[14] = "Prologue",
		[15] = "Pledge",
		[16] = "Companion",
		[17] = "Tales of Tribute",
		[18] = "Scribing",
		[19] = "Favor",
		[20] = "Tamriel Tale",
	};

	private static readonly Dictionary<int, string> RepeatTypes = new()
	{
		[0] = string.Empty,
		[1] = "Immediately",
		[2] = "Daily",
		[3] = "Once per event"
	};

	private static readonly Dictionary<Visibility, string> Visibilities = new()
	{
		[Visibility.Normal] = string.Empty,
		[Visibility.Hint] = "hint",
		[Visibility.Optional] = "optional",
		[Visibility.Hidden] = "hidden",
	};
	#endregion

	#region Fields
	private readonly Dictionary<Title, QuestData> quests = [];
	#endregion

	#region Constructors
	[JobInfo("Quests", "ESO Update")]
	public EsoQuests(JobManager jobManager)
		: base(jobManager)
	{
		var title = TitleFactory.FromUnvalidated(this.Site, jobManager.WikiInfo.ResultsPage + "/ESO Quests");
		this.SetTemporaryResultHandler(new PageResultHandler(title, false));
	}
	#endregion

	#region Private Enumerations
	private enum Visibility
	{
		Normal = -1,
		Hint,
		Optional,
		Hidden,
	}
	#endregion

	#region Public Override Properties
	public override string LogName => "Create Missing ESO Quests";
	#endregion

	#region Protected Override Methods
	protected override void BeforeLoadPages()
	{
		this.StatusWriteLine("Getting ESO titles");
		var existing = this.GetQuestIdsFromWiki();
		var filteredQuests = GetQuestData(existing);
		var questNames = new HashSet<string>(StringComparer.Ordinal);
		foreach (var quest in filteredQuests)
		{
			// Only get unique names
			questNames.Add(quest.Name);
		}

		var titleChecker = new TitleCollection(this.Site, UespNamespaces.Online, questNames);
		var disambigs = titleChecker.Load(PageModules.Info | PageModules.Properties | PageModules.Links, true);

		var ignoredQuests = this.BuildQuestInfo(existing, filteredQuests, disambigs);
		this.ReportIgnoredQuests(ignoredQuests);

		var questsById = new Dictionary<long, QuestData>();
		var sb = new StringBuilder(this.quests.Count * 7);
		if (this.quests.Count > 0)
		{
			foreach (var (_, quest) in this.quests)
			{
				questsById.Add(quest.Id, quest);
				sb
					.Append(',')
					.Append(quest.Id);
			}

			sb.Remove(0, 1);
		}

		var whereText = sb.ToString();
		if (whereText.Length > 0)
		{
			this.GetStages(questsById, whereText);
			this.GetConditions(questsById, whereText);
			this.GetRewards(questsById, whereText);
		}

		this.GetPlaces();
	}

	protected override string GetEditSummary(Page page) => this.LogName;

	protected override void LoadPages()
	{
		foreach (var quest in this.quests)
		{
			var page = this.Site.CreatePage(quest.Key);
			this.PageMissing(page); // TODO: This shouldn't need to be called manually.
			this.Pages.Add(page);
		}
	}

	protected override void PageMissing(Page page)
	{
		var quest = this.quests[page.Title];
		SortedSet<string> locs = new(StringComparer.Ordinal);
		var mergedStages = this.MergeStages(quest, locs);
		var journalEntries = GetJournalEntries(mergedStages);
		if (!string.IsNullOrEmpty(quest.EndJournalText) &&
			(journalEntries.Count == 0 || !journalEntries[^1].Contains(quest.EndJournalText, StringComparison.OrdinalIgnoreCase)))
		{
			journalEntries.Add(quest.EndJournalText);
		}

		var sb = new StringBuilder()
			.Append("{{Minimal|quest}}");
		if (EsoSpace.GuessMod(quest.Zone, null) is string mod)
		{
			sb
				.Append("{{Mod Header|")
				.Append(mod)
				.Append("}}");
		}

		sb
			.AppendLine("{{ONQP Header")
			.AppendLine("|summaryWritten=")
			.AppendLine("|summaryChecked=")
			.AppendLine("|walkthroughWritten=")
			.AppendLine("|walkthroughChecked=")
			.AppendLine("|stagesWritten=")
			.AppendLine("|stagesChecked=")
			.Append("}}");

		var questTypeText = QuestTypes[quest.Type]; // Split out because this can cause an error when a new type is introduced.
		sb
			.Append("{{")
			.AppendLine(TemplateName)
			.Append("|ID=")
			.AppendLine(quest.InternalId >= 0 ? quest.InternalId.ToStringInvariant() : string.Empty)
			.Append("|type=")
			.AppendLine(questTypeText)
			.AppendLine("|image=")
			.AppendLine("|imgdesc=")
			.AppendLine("|description=")
			.Append("|Zone=")
			.AppendLine(quest.Zone)
			.AppendLine("|Faction=")
			.Append("|Obj=")
			.AppendLine(quest.Objective)
			.AppendLine("|Giver=")
			.Append("|Loc=")
			.AppendJoin(", ", locs)
			.AppendLine()
			.AppendLine("|Prereq=")
			.AppendLine("|Prev=")
			.AppendLine("|Next=")
			.AppendLine("|Conc=")
			.Append("|Reward=")
			.AppendLine(quest.GetRewardText())
			.Append("|XP=")
			.AppendLine(quest.XP)
			.Append("|Journal=")
			.AppendLine(quest.BackgroundText);
		if (!string.IsNullOrWhiteSpace(quest.EndBackgroundText) &&
			!quest.EndBackgroundText.OrdinalICEquals(quest.BackgroundText))
		{
			sb
				.Append("\n\n'''End text''': ")
				.Append(quest.EndBackgroundText);
		}

		if (quest.RepeatType > 0)
		{
			sb.Append("|Repeatable=").AppendLine(RepeatTypes[quest.RepeatType]);
		}

		sb
			.AppendLine("}}")
			.AppendLine()
			.AppendLine("==Quick Walkthrough==")
			.AppendLine("<!-- Instructions: Provide a point-by-point list of the key tasks that need to be completed for this quest. Spoilers should be avoided in the quick walkthrough. -->");
		if (!string.IsNullOrEmpty(quest.GoalText))
		{
			sb
				.Append("# ")
				.Append(quest.GoalText);
		}

		sb
			.AppendLine()
			.AppendLine("==Detailed Walkthrough==")
			.Append("<!-- Instructions: The detailed walkthrough should provide full information about the quest, organized into paragraphs. Spoilers belong in this section.-->");
		sb
			.AppendLine("<!--")
			.AppendLine()
			.AppendLine("==Notes==")
			.AppendLine("Instructions: Add any miscellaneous notes about the quest here.--><!--")
			.AppendLine()
			.AppendLine("==Bugs==")
			.AppendLine("Instructions: Add any bugs using the following format:")
			.AppendLine("{{Bug|Bug description}}")
			.AppendLine("** Workaround")
			.AppendLine("-->")
			.AppendLine()
			.AppendLine("==Quest Stages==");
		if (journalEntries.Count > 0)
		{
			sb.AppendLine("{{Online Journal Entries");
			foreach (var entry in journalEntries)
			{
				sb.AppendLine(entry);
			}

			sb.AppendLine("}}");
		}

		sb
			.AppendLine("{{Online Quest Stages Notes}}")
			.AppendLine()
			.AppendLine("{{Stub|Quest}}");

		page.Text = sb.ToString();
	}

	protected override void PageLoaded(Page page)
	{
		// TODO: Nothing to do here since this is a create-only job.
	}
	#endregion

	#region Private Static Methods
	private static string GetRewardInfo(Reward reward)
	{
		if (reward.RewardType == 1)
		{
			return $"{{{{ESO Gold|<!--{reward.Quantity}-->}}}} Gold";
		}

		var rewardInfo = string.Empty;
		if (reward.Quantity > 1)
		{
			rewardInfo += $"{reward.Quantity} ";
		}

		if (reward.ItemId == 0 && reward.CollectId == 0)
		{
			return rewardInfo + reward.Name;
		}

		var sb = new StringBuilder();
		sb
			.Append("{{Item Link|")
			.Append(reward.Name);
		if (reward.ItemId != 0)
		{
			sb
				.Append("|id=")
				.Append(reward.ItemId);
		}

		if (reward.CollectId != 0)
		{
			sb
				.Append("|collectid=")
				.Append(reward.CollectId);
		}

		if (reward.Quality > -1)
		{
			sb
				.Append("|quality=")
				.Append(reward.Quality);
		}

		sb.Append("|summary=1}}");
		return sb.ToString();
	}

	private static Condition ConditionFromRow(IDataRecord row) => new(
		isComplete: (sbyte)row["isComplete"] == 1,
		isFail: (sbyte)row["isFail"] == 1,
		questId: (long)row["questId"],
		stepId: (long)row["questStepId"],
		text: EsoLog.ConvertEncoding((string)row["text"]));

	private static List<string> GetJournalEntries(Dictionary<string, List<Condition>> mergedStages)
	{
		List<string> journalEntries = [];
		foreach (var kvp in mergedStages)
		{
			var split = kvp.Key.Split(TextArrays.At);
			if (split[0].Length > 2)
			{
				journalEntries.Add(split[0]);
			}

			journalEntries.AddRange(QuestObjectives(split[1], kvp.Value));
		}

		return journalEntries;
	}

	private static List<QuestData> GetQuestData(PageCollection existing)
	{
		// Compile list of existing IDs that can be ignored.
		// Adds to pre-designated manual overrides in field declaration.
		var ignore = new HashSet<long>(existing.Count);
		foreach (var page in existing)
		{
			var variables = (VariablesPageModule)page.Custom[VariablesPageModule.PropertyName];
			if (variables.GetVariable("ID") is string idText)
			{
				var split = idText.Split(',');
				foreach (var id in split)
				{
					var trimmedId = id.Trim();
					if (long.TryParse(trimmedId, NumberStyles.Integer, existing.Site.Culture, out var questId))
					{
						ignore.Add(questId);
					}
				}
			}
		}

		// Retrieve quest data from database
		var retval = new List<QuestData>();
		foreach (var quest in Database.RunQuery(EsoLog.Connection, QuestQuery, QuestDataFromRow))
		{
			var fullPageName = "Online:" + quest.Name;
			if (!ignore.Contains(quest.InternalId) &&
				!existing.Contains(fullPageName) &&
				!existing.Contains(fullPageName + " (quest)"))
			{
				retval.Add(quest);
			}
		}

		return retval;
	}

	private static QuestData QuestDataFromRow(IDataRecord row)
	{
		var name = EsoLog.ConvertEncoding((string)row["name"]);
		var offset = name.IndexOf('\n', StringComparison.Ordinal);
		if (offset != -1)
		{
			name = name[..offset];
		}

		offset = name.LastIndexOf(" (", StringComparison.Ordinal);
		if (offset != -1)
		{
			name = name[..offset];
		}

		var zone = EsoLog.ConvertEncoding((string)row["zone"]);
		if (zone.Length == 0 || zone.OrdinalEquals("Tamriel"))
		{
			zone = EsoLog.ConvertEncoding((string)row["locationZone"]);
			if (zone.OrdinalEquals("Tamriel"))
			{
				zone = string.Empty;
			}
		}

		return new QuestData(
			id: (long)row["id"],
			backgroundText: EsoLog.ConvertEncoding((string)row["backgroundText"]),
			confirmText: EsoLog.ConvertEncoding((string)row["confirmText"]),
			declineText: EsoLog.ConvertEncoding((string)row["declineText"]),
			endBackgroundText: EsoLog.ConvertEncoding((string)row["endBackgroundText"]),
			endDialogueText: EsoLog.ConvertEncoding((string)row["endDialogText"]),
			endJournalText: EsoLog.ConvertEncoding((string)row["endJournalText"]),
			goalText: EsoLog.ConvertEncoding((string)row["goalText"]),
			internalId: (int)row["internalId"],
			level: (sbyte)row["level"],
			name: name,
			objective: EsoLog.ConvertEncoding((string)row["objective"]),
			repeatType: (short)row["repeatType"],
			type: (short)row["type"],
			zone: zone);
	}

	private static List<string> QuestObjectives(string objectiveType, List<Condition> conditions)
	{
		List<string> retval = [];
		foreach (var condition in conditions)
		{
			if (condition.Text.Length > 0 && !condition.Text.OrdinalEquals("TRACKER GOAL TEXT"))
			{
				var conditionText = condition.Text.TrimEnd(TextArrays.Colon);
				var fullText = $"{{{{Online Quest Objective|{objectiveType}|{conditionText}}}}}";
				if (!retval.Contains(fullText, StringComparer.Ordinal))
				{
					retval.Add(fullText);
				}
			}
		}

		return retval;
	}

	private static Reward RewardFromRow(IDataRecord row) => new(
		(int)row["collectId"],
		(int)row["itemId"],
		(short)row["type"],
		EsoLog.ConvertEncoding((string)row["name"]),
		(sbyte)row["quality"],
		(int)row["quantity"],
		(long)row["questId"]);

	private static Stage StageFromRow(IDataRecord record) => new(
		(long)record["id"],
		(long)record["questId"],
		EsoLog.ConvertEncoding((string)record["text"]),
		(Visibility)(sbyte)record["visibility"],
		EsoLog.ConvertEncoding((string)record["zone"]));
	#endregion

	#region Private Methods
	private List<(Title Title, QuestData QuestData)> BuildQuestInfo(PageCollection existing, List<QuestData> allQuests, PageCollection disambigs)
	{
		var ignoredQuests = new List<(Title, QuestData)>();
		for (var i = allQuests.Count - 1; i >= 0; i--)
		{
			var quest = allQuests[i];
			var questTitle = TitleFactory.FromUnvalidated(this.Site[UespNamespaces.Online], quest.Name);
			if (disambigs.GetMapped(questTitle) is not Page checkPage)
			{
				continue;
			}

			var add = !existing.Contains(questTitle) && !existing.Contains(checkPage.Title);
			if (add && (checkPage.IsRedirect || checkPage.IsDisambiguation == true))
			{
				foreach (var link in checkPage.Links)
				{
					if (link.Namespace == UespNamespaces.Online &&
						existing.Contains(link))
					{
						add = false;
						break;
					}
				}
			}

			if (add)
			{
				var titleName = checkPage.Exists
					? checkPage.Title.FullPageName() + " (quest)"
					: checkPage.Title.FullPageName();
				var title = (Title)TitleFactory.FromUnvalidated(this.Site, titleName);
				if (!this.quests.TryAdd(title, quest))
				{
					ignoredQuests.Add((title, quest));
				}
			}
		}

		return ignoredQuests;
	}

	private void GetConditions(Dictionary<long, QuestData> idToQuest, string whereText)
	{
		this.StatusWriteLine("Getting condition data");
		var conditions = Database.RunQuery(EsoLog.Connection, ConditionQuery.Replace("<questIds>", whereText, StringComparison.Ordinal), ConditionFromRow);
		foreach (var condition in conditions)
		{
			var quest = idToQuest[condition.QuestId];
			if (quest.Stages.Find(item => item.Id == condition.StepId) is Stage stage)
			{
				stage.Conditions.Add(condition);
			}
		}
	}

	private void GetPlaces()
	{
		var places = EsoSpace.GetPlaces(this.Site);
		foreach (var quest in this.quests)
		{
			if (!string.IsNullOrEmpty(quest.Value.Zone))
			{
				if (places[quest.Value.Zone] is Place place)
				{
					while (!place.TypeText.OrdinalEquals("Zone") && place.Zone != null && places[place.Zone] is Place newZone)
					{
						place = newZone;
					}

					quest.Value.Zone = place.TitleName;
				}
			}
			else
			{
				this.StatusWriteLine("Still need to check .Value.Zone.");
			}
		}
	}

	private PageCollection GetQuestIdsFromWiki()
	{
		var retval = this.Site.GetMetaVariables(PageModules.Info | PageModules.Properties, true, "ID");
		retval.GetBacklinks("Template:" + TemplateName, BacklinksTypes.EmbeddedIn);
		return retval;
	}

	private void GetRewards(Dictionary<long, QuestData> idToQuest, string whereText)
	{
		this.StatusWriteLine("Getting rewards data");
		var rewardData = Database.RunQuery(EsoLog.Connection, RewardsQuery.Replace("<questIds>", whereText, StringComparison.Ordinal), RewardFromRow);
		var rewards = new List<Reward>();
		var previousRewards = new HashSet<long>();
		foreach (var reward in rewardData)
		{
			var quest = idToQuest[reward.QuestId];
			if (!previousRewards.Add(reward.ItemId))
			{
				quest.AddReward(reward);
			}
		}
	}

	private void GetStages(Dictionary<long, QuestData> idToQuest, string whereText)
	{
		this.StatusWriteLine("Getting stage data");
		var stages = Database.RunQuery(EsoLog.Connection, StageQuery.Replace("<questIds>", whereText, StringComparison.Ordinal), StageFromRow);
		foreach (var stage in stages)
		{
			var quest = idToQuest[stage.QuestId];
			quest.Stages.Add(stage);
		}
	}

	private Dictionary<string, List<Condition>> MergeStages(QuestData quest, SortedSet<string> locs)
	{
		Dictionary<string, List<Condition>> mergedStages = new(StringComparer.Ordinal);
		foreach (var stage in quest.Stages)
		{
			if (!stage.Zone.OrdinalEquals("Tamriel") && !stage.Zone.OrdinalEquals(quest.Zone))
			{
				Title title = TitleFactory.FromUnvalidated(this.Site[UespNamespaces.Online], stage.Zone);
				locs.Add(SiteLink.ToText(title, LinkFormat.LabelName));
			}

			var stageText = $"|{stage.FinishText}|{stage.Text}@{Visibilities[stage.Visibility]}";
			if (!mergedStages.TryGetValue(stageText, out var list))
			{
				list = [];
				mergedStages.Add(stageText, list);
			}

			foreach (var condition in stage.Conditions)
			{
				if (!list.Contains(condition))
				{
					list.Add(condition);
				}
			}
		}

		return mergedStages;
	}

	private void ReportIgnoredQuests(List<(Title Title, QuestData QuestData)> ignoredQuests)
	{
		if (ignoredQuests.Count > 0)
		{
			this.WriteLine("The following quests were ignored because there is an existing, identically named quest which is assumed to be the parent quest. Information may need to be moved to the correct page by hand or the quest may need separate pages created to allow for faction or region differences.");
			foreach (var (title, questData) in ignoredQuests)
			{
				this.WriteLine($"* {SiteLink.ToText(title)} (Log: [http://esolog.uesp.net/viewlog.php?action=view&record=uniqueQuest&id={questData.Id} {questData}])");
			}
		}
	}

	#endregion

	#region Private Classes
	private sealed class Condition(bool isComplete, bool isFail, long questId, long stepId, string text) : IEquatable<Condition>
	{
		#region Public Properties
		public bool IsComplete { get; } = isComplete;

		public bool IsFail { get; } = isFail;

		public long QuestId { get; } = questId;

		public long StepId { get; } = stepId;

		public string Text { get; } = text;

		public bool Equals(Condition? other) =>
			other != null &&
			this.IsComplete == other.IsComplete &&
			this.IsFail == other.IsFail &&
			this.Text.OrdinalEquals(other.Text);
		#endregion

		#region Public Override Methods
		public override bool Equals(object? obj) => this.Equals(obj as Condition);

		public override int GetHashCode() => HashCode.Combine(this.IsComplete, this.IsFail, this.Text);
		#endregion
	}

	private sealed class QuestData(long id, string backgroundText, string confirmText, string declineText, string endBackgroundText, string endDialogueText, string endJournalText, string goalText, int internalId, sbyte level, string name, string objective, short repeatType, short type, string zone)
	{
		#region Fields
		private readonly List<Reward> rewards = [];
		#endregion

		#region Public Properties
		public string BackgroundText { get; } = backgroundText;

		public string ConfirmText { get; } = confirmText;

		public string DeclineText { get; } = declineText;

		public string EndBackgroundText { get; } = endBackgroundText;

		public string EndDialogueText { get; } = endDialogueText;

		public string EndJournalText { get; } = endJournalText;

		public string GoalText { get; } = goalText;

		public long Id { get; } = id;

		public int InternalId { get; internal set; } = internalId;

		public sbyte Level { get; } = level;

		public string Name { get; } = name;

		public string Objective { get; } = objective;

		public int RepeatType { get; } = repeatType;

		public List<Stage> Stages { get; } = [];

		public int Type { get; } = type;

		public string? XP { get; private set; }

		public string Zone { get; set; } = zone;
		#endregion

		#region Public Methods
		public void AddReward(Reward reward)
		{
			if (reward.RewardType == -1)
			{
				this.XP = $"{{{{ESO XP|<!--{reward.Quantity}-->}}}} XP";
			}
			else
			{
				this.rewards.Add(reward);
			}
		}

		public string GetRewardText()
		{
			var rewardInfos = new List<string>();
			foreach (var reward in this.rewards)
			{
				rewardInfos.Add(GetRewardInfo(reward));
			}

			return string.Join("<br>", rewardInfos);
		}
		#endregion

		#region Public Override Methods
		public override string ToString() => this.Name;
		#endregion
	}

	private sealed class Reward(int collectId, int itemId, int rewardType, string name, int quality, int quantity, long questId)
	{
		#region Public Properties
		public int CollectId { get; } = collectId;

		public int ItemId { get; } = itemId;

		public int RewardType { get; } = rewardType;

		public string Name { get; } = name;

		public int Quality { get; } = quality;

		public int Quantity { get; } = quantity;

		public long QuestId { get; } = questId;
		#endregion
	}

	private sealed class Stage(long id, long questId, string text, Visibility visibility, string zone)
	{
		#region Public Properties
		public List<Condition> Conditions { get; } = [];

		public string FinishText
		{
			get
			{
				foreach (var condition in this.Conditions)
				{
					// Failure with no text seems to indicate possibility of failure of previous condition, but not guaranteed, so we ignore that.
					if (condition.IsFail && condition.Text.Length > 0)
					{
						return "fail";
					}

					if (condition.IsComplete)
					{
						return "fin";
					}
				}

				return string.Empty;
			}
		}

		public long Id { get; } = id;

		public long QuestId { get; } = questId;

		public string Text { get; } = text;

		public Visibility Visibility { get; } = visibility;

		public string Zone { get; } = zone;
		#endregion

		#region Public Override Methods
		public override string ToString() => this.Text;
		#endregion
	}
	#endregion
}