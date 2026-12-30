namespace RobinHood70.HoodBot.Jobs;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using RobinHood70.CommonCode;
using RobinHood70.HoodBot.Jobs.JobModels;
using RobinHood70.HoodBot.Uesp;
using RobinHood70.Robby;
using RobinHood70.Robby.Design;
using RobinHood70.Robby.Parser;
using RobinHood70.WikiCommon.Parser;
using RobinHood70.WikiCommon.Parser.Basic;

internal sealed class SFFactions : CreateOrUpdateJob<SFFactions.Redirect>
{
	#region Private Constants
	private const string PageLetterPrefix = "Starfield:Factions ";
	#endregion

	#region Fields
	private readonly TitleCollection npcs;
	#endregion

	#region Constructors
	[JobInfo("Factions", "Starfield")]
	public SFFactions(JobManager jobManager)
		: base(jobManager)
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		this.StatusWriteLine("This job must be run AFTER the creature and NPC updates.");
		this.npcs = new TitleCollection(this.Site);
	}
	#endregion

	#region Protected Override Properties
	protected override string? GetDisambiguator(Redirect item) => "faction";
	#endregion

	#region Protected Override Methods
	protected override string GetEditSummary(Page page) => "Create/update faction page";

	protected override TitleDictionary<Redirect> GetExistingItems() => [];

	protected override void GetExternalData()
	{
		// NOTE: This was a hasty conversion to the new format that just stuffs everything in GetExternalData(). If used again in the future, it should probably be separated into its proper GetExternal/GetExisting/GetNew components.
		var newFactions = GetFactions(GameInfo.Starfield.ModFolder);
		if (newFactions.Count == 0)
		{
			return;
		}

		var allMembers = this.GetFactionMembers();
		AddMembersToNewFactions(allMembers, newFactions);

		var existing = this.GetFactionPages();
		this.AddSectionsToExisting(existing, newFactions);
		UpdateFromSections(existing);

		this.StatusWriteLine("Getting NPC info");
		this.npcs
			.GetCategoryMembers("Starfield-NPCs")
			.GetCategoryMembers("Starfield-Creatures-All");
		this.AddMembersToExistingFactions(existing, allMembers);
		this.AddFactionPages(existing);
		this.Items.AddRange(this.GetRedirects(newFactions));
	}

	protected override TitleDictionary<Redirect> GetNewItems() => [];

	protected override string GetNewPageText(Title title, Redirect item)
	{
		var retval = $"#REDIRECT [[Starfield:Factions {item.Letter}#{item.Section}]] [[Category:Redirects to Broader Subjects]] [[Category:Starfield-Factions]]";
		var origName = (this.GetDisambiguator(item) is string disambig && title.PageName.EndsWith(" (" + disambig + ")", StringComparison.Ordinal))
			? title.PageName[..(disambig.Length + 3)]
			: title.PageName;
		var data = string.Empty;
		if (item.AltName is not null)
		{
			data += "|altname=" + item.AltName;
		}

		if (origName.Contains('(', StringComparison.Ordinal))
		{
			data += "|catname=" + origName;
		}

		if (data.Length > 0)
		{
			retval += "\n{{Faction Data" + data + "}}";
		}

		return retval;
	}

	protected override void ItemPageLoaded(SiteParser parser, Redirect item)
	{
		if (!parser.Page.IsRedirect)
		{
			throw new InvalidOperationException("Page is not a redirect!");
		}
	}
	#endregion

	#region Private Static Methods
	private static void AddMembersToNewFactions(Dictionary<string, Members> allMembers, List<Faction> newFactions)
	{
		foreach (var faction in newFactions)
		{
			var factionMembers = allMembers.TryGetValue(faction.EditorId, out var membs)
				? membs
				: [];
			faction.Members.AddRange(factionMembers);
		}
	}

	private static string BuildSectionText(Faction faction, bool addHeader)
	{
		var sb = new StringBuilder();
		var formId = faction.FormId[0..1].OrdinalEquals("00")
			? faction.FormId
			: "xx" + faction.FormId[2..];
		sb
			.Append("{{Factions\n")
			.Append($"|edid={faction.EditorId}\n")
			.Append($"|formid={formId}\n");
		if (GameInfo.Starfield.ModTemplate.Length > 0)
		{
			sb.Append($"|dlctemplate={GameInfo.Starfield.ModTemplate}\n");
		}

		if (addHeader)
		{
			sb.Append("|header=1\n");
		}

		sb.Append("}}\n\n");

		return sb.ToString();
	}

	private static List<Faction> GetFactions(string folder)
	{
		var factions = new List<Faction>();
		var csvName = folder + "Factions.csv";
		if (!File.Exists(csvName))
		{
			return factions;
		}

		var options = new CsvOptions { Encoding = Encoding.GetEncoding(1252) };
		var csv = new CsvFile(csvName, options);

		foreach (var row in csv.ReadRows())
		{
			var formId = UespFunctions.FixFormId(row["FormID"]);
			var edid = row["EditorID"].Trim();
			var name = row["Name"]
				.Replace("[", string.Empty, StringComparison.Ordinal)
				.Replace("]", string.Empty, StringComparison.Ordinal)
				.Trim();
			var faction = new Faction(formId, edid, name, []);

			factions.Add(faction);
		}

		return factions;
	}

	private static void UpdateFromSections(Dictionary<Title, SectionDictionary> factionSections)
	{
		foreach (var (title, sections) in factionSections)
		{
			switch (sections.Count)
			{
				case 0:
					continue;
				case 1:
					throw new InvalidOperationException();
				default:
					sections.Parser.FromSections(sections.Values);
					break;
			}
		}
	}
	#endregion

	#region Private Methods
	private void AddFactionPages(Dictionary<Title, SectionDictionary> existing)
	{
		foreach (var item in existing.Values)
		{
			item.Parser.UpdatePage();
			this.Pages.Add(item.Parser.Page);
		}
	}

	private void AddMembersToExistingFactions(Dictionary<Title, SectionDictionary> existing, Dictionary<string, Members> allMembers)
	{
		var factionMembersTitle = TitleFactory.FromTemplate(this.Site, "Factions/Members");
		var factionTitle = TitleFactory.FromTemplate(this.Site, "Factions");
		var listTitle = TitleFactory.FromTemplate(this.Site, "List");
		foreach (var (edid, newMembers) in allMembers)
		{
			foreach (var item in existing.Values)
			{
				var parser = item.Parser;
				if (parser.FindTemplate(t =>
					t.GetTitle(this.Site) == factionTitle &&
					t.GetValue("edid").OrdinalICEquals(edid)) is not TemplateNode template)
				{
					continue;
				}

				var membersNode = template.AddIfNotExists("members", "{{Factions/Members\n  }}", ParameterFormat.Packed);
				var factionMembersTemplate = membersNode.Value.FindTemplate(factionMembersTitle) ?? throw new InvalidOperationException();
				var factionMembersNode = factionMembersTemplate.AddIfNotExists("members", string.Empty, ParameterFormat.Packed);
				if (factionMembersNode.Value.FindTemplate(listTitle) is not TemplateNode listTemplate)
				{
					listTemplate = factionMembersNode.Factory.TemplateNodeFromParts("List");
					factionMembersNode.Value.Add(listTemplate);
				}

				var sep = listTemplate.AddIfNotExists("sep", "\", \"\n    ", ParameterFormat.Verbatim);
				var innerMembers = new SortedDictionary<Title, IList<IWikiNode>>(NaturalTitleComparer.Instance);

				// Add existing members, using first link found as title but retaining full parsed text as value.
				foreach (var (_, parameter) in listTemplate.GetNumericParameters())
				{
					if (parameter.Value.Find<LinkNode>() is LinkNode linkNode)
					{
						var siteLink = SiteLink.FromLinkNode(this.Site, linkNode);
						innerMembers.TryAdd(siteLink.Title, parameter.Value);
					}
				}

				// Add new members.
				foreach (var member in newMembers)
				{
					var title = this.FindNpc(member);
					var link = new SiteLink(title);
					var linkText = link.AsLink(LinkFormat.PipeTrick);
					var modTemplate = member.FromMod ? GameInfo.Starfield.ModTemplate : string.Empty;
					var nodes = parser.Factory.Parse(linkText + modTemplate);
					innerMembers.TryAdd(title, nodes);
				}

				// Strip out all numeric parameters so we can re-add them below.
				for (var i = listTemplate.Parameters.Count - 1; i >= 0; --i)
				{
					var param = listTemplate.Parameters[i];
					if (param.Anonymous || param.GetNumberFromName() > 0)
					{
						listTemplate.Parameters.RemoveAt(i);
					}
				}

				// Re-add numeric parameters.
				foreach (var member in innerMembers)
				{
					var param = parser.Factory.ParameterNode(null, member.Value);
					param.Value.Trim();
					param.Value.AddText("\n    ");
					listTemplate.Parameters.Add(param);
				}

				// Re-format last parameter to remove spaces.
				if (listTemplate.Parameters.Count > 0)
				{
					var parameter = listTemplate.Parameters[^1];
					parameter.Value.TrimEnd();
					parameter.Value.AddText("\n");
				}
			}
		}
	}

	private void AddSectionsToExisting(Dictionary<Title, SectionDictionary> existing, List<Faction> factions)
	{
		// TODO: Handle Anchor section sorting.
		var groupedSections = new Dictionary<string, List<Faction>>(StringComparer.OrdinalIgnoreCase);
		foreach (var faction in factions)
		{
			if (!groupedSections.TryGetValue(faction.SectionName, out var list))
			{
				list = [];
				groupedSections.Add(faction.SectionName, list);
			}

			list.Add(faction);
		}

		var factory = WikiNodeFactory.DefaultInstance;
		foreach (var (sectionName, list) in groupedSections)
		{
			list.Sort((f1, f2) => f1.EditorId.CompareTo(f2.EditorId, StringComparison.Ordinal));
			var keyLetter = PageLetterMenu.GetIndexFromText(sectionName);
			var keyTitle = TitleFactory.FromUnvalidated(this.Site, PageLetterPrefix + keyLetter);
			var sections = existing[keyTitle];
			foreach (var faction in list)
			{
				var groupExists = sections.TryGetValue(sectionName, out var section);
				var sectionText = BuildSectionText(faction, groupExists || list.Count > 1);
				if (section is not null)
				{
					this.ConfirmInitialHeader(section);
					section.Content.AddParsed(sectionText);
				}
				else
				{
					if (sections.Count == 0)
					{
						var factionHeader = Section.FromText(factory, null, "{{Faction Header}}\n");
						sections.Add(string.Empty, factionHeader);
					}

					var title = GameInfo.Starfield.ModTemplate.Length == 0
						? faction.SectionName
						: $"{{{{Anchor|{faction.SectionName}}}}}{GameInfo.Starfield.ModTemplate}";
					section = Section.FromText(factory, title, sectionText);
					sections.Add(faction.SectionName, section);
				}
			}
		}
	}

	private void ConfirmInitialHeader(Section section)
	{
		if (section.Content.FindTemplate(this.Site, "Factions") is TemplateNode firstFaction)
		{
			firstFaction.AddIfNotExists("header", "1", ParameterFormat.OnePerLine);
		}
	}

	private Title FindNpc(Member member)
	{
		var name = member.Name;
		return
			this.npcs.TryGetValue("Starfield:" + name + " (NPC)", out var found) ? found :
			this.npcs.TryGetValue("Starfield:" + name + " (creature)", out found) ? found :
			TitleFactory.FromUnvalidated(this.Site, "Starfield:" + name);
	}

	private Dictionary<string, Members> GetFactionMembers()
	{
		var members = new Dictionary<string, Members>(StringComparer.Ordinal);
		this.LoadNpcsFromFile(members, false);
		if (!GameInfo.Starfield.BaseFolder.OrdinalEquals(GameInfo.Starfield.ModFolder))
		{
			this.LoadNpcsFromFile(members, true);
		}

		return members;
	}

	private Dictionary<Title, SectionDictionary> GetFactionPages()
	{
		var titles = PageLetterMenu.GetTitles(this.Site, PageLetterPrefix, false);
		var existing = new PageCollection(this.Site).GetTitles(titles);
		var retval = new Dictionary<Title, SectionDictionary>();
		foreach (var page in existing)
		{
			if (GameInfo.Starfield.BaseFolder.OrdinalEquals(GameInfo.Starfield.ModFolder))
			{
				page.Text = string.Empty;
			}

			var sortedSections = new SectionDictionary(page);
			retval.Add(page.Title, sortedSections);
		}

		return retval;
	}

	private Dictionary<Title, Redirect> GetRedirects(IEnumerable<Faction> factions)
	{
		var retval = new Dictionary<Title, Redirect>();
		foreach (var faction in factions)
		{
			var name = faction.Name;
			if (name.Length > 0)
			{
				retval.TryAdd(TitleFactory.FromUnvalidated(this.Site, "Starfield:" + name), new Redirect(name[0], name, null));
			}

			retval.TryAdd(TitleFactory.FromUnvalidated(this.Site, "Starfield:" + faction.EditorId), new Redirect(faction.SectionName[0], faction.SectionName, faction.NameOnly));
		}

		return retval;
	}

	private void LoadNpcsFromFile(Dictionary<string, Members> members, bool fromMod)
	{
		var folder = fromMod
			? GameInfo.Starfield.ModFolder
			: GameInfo.Starfield.BaseFolder;
		var factionsByFormId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var faction in GetFactions(GameInfo.Starfield.BaseFolder))
		{
			factionsByFormId.Add(faction.FormId, faction.SectionName);
		}

		var options = new CsvOptions { Encoding = Encoding.GetEncoding(1252) };
		var csv = new CsvFile(folder + "Npcs.csv", options);

		foreach (var row in csv.ReadRows())
		{
			var name = row["Name"].Trim();
			var factionText = row["Factions"].Trim();
			if (name.Length == 0 || factionText.Length == 0)
			{
				continue;
			}

			var factions = factionText.Split(TextArrays.Comma);
			foreach (var faction in factions)
			{
				var split = faction.Split(TextArrays.Parentheses);
				var factionName = split[0].Trim();
				if (factionName.StartsWith("0x", StringComparison.Ordinal))
				{
					factionName = factionsByFormId[factionName[2..]];
				}

				var rank = split.Length > 1
					? (sbyte)byte.Parse(split[1], this.Site.Culture)
					: (sbyte)0;
				if (!members.TryGetValue(factionName, out var memberList))
				{
					memberList = [];
					members[factionName] = memberList;
				}

				var member = new Member(name, rank, fromMod);
				memberList.Add(member);
			}
		}
	}
	#endregion

	#region Internal Records
	internal sealed record Redirect(char Letter, string Section, string? AltName);
	#endregion

	#region Private Records
	private sealed record Member(string Name, sbyte Rank, bool FromMod);
	#endregion

	#region Private Classes
	[DebuggerDisplay("{EditorId}")]
	private sealed class Faction(string formId, string editorId, string name, List<Member> members)
	{
		public string EditorId { get; } = editorId;

		public string FormId { get; } = formId;

		public List<Member> Members { get; } = members;

		public string Name { get; } = name;

		public string? NameOnly { get; } = name.Length == 0 || name.OrdinalEquals(editorId) ? null : name;

		public string SectionName { get; } = name.Length == 0 ? editorId : name;
	}

	private sealed class MemberSorter : IComparer<Member>
	{
		public static MemberSorter Instance { get; } = new MemberSorter();

		public int Compare(Member? x, Member? y)
		{
			if (x is null)
			{
				return y is null ? 0 : -1;
			}

			if (y is null)
			{
				return 1;
			}

			var rankSort = y.Rank.CompareTo(x.Rank);
			return rankSort == 0
				? x.Name.CompareTo(y.Name, StringComparison.Ordinal)
				: rankSort;
		}
	}

	private sealed class Members : SortedSet<Member>
	{
		public Members()
			: base(MemberSorter.Instance)
		{
		}
	}

	// This class is mostly for readability, so we don't have to specify SortedDictionary<> all over the place.
	private sealed class SectionDictionary : SortedDictionary<string, Section>
	{
		// Convenience class to allow sections to travel with their parent parser.
		public SectionDictionary(Page page)
			: base(GetComparer(page))
		{
			this.Parser = new SiteParser(page);
			var sections = this.Parser.ToSections(2);
			if (page.Text.Length > 0)
			{
				sections[^1].Content.AddText("\n\n");
				foreach (var section in sections)
				{
					this.Add(section.GetTitle() ?? string.Empty, section);
				}
			}
		}

		public SiteParser Parser { get; }

		private static FlatteningComparer GetComparer(Page page)
		{
			ArgumentNullException.ThrowIfNull(page);
			var context = new Context(page.Site);
			context.AddTemplateHandler("SS", Context.Ignore);
			return new FlatteningComparer(context, StringComparer.OrdinalIgnoreCase);
		}
	}
	#endregion
}