namespace RobinHood70.HoodBot.Jobs;

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using RobinHood70.CommonCode;
using RobinHood70.HoodBot.Design;
using RobinHood70.HoodBot.Jobs.Design;
using RobinHood70.HoodBot.Jobs.JobModels;
using RobinHood70.HoodBot.Uesp;
using RobinHood70.Robby;
using RobinHood70.Robby.Design;
using RobinHood70.Robby.Parser;
using RobinHood70.WikiCommon;
using RobinHood70.WikiCommon.Parser;

internal sealed class EsoCollectibles : CreateOrUpdateJob<Collectible>
{
	#region Private Constants

	// Includes only collectibles that have a referenceId (i.e., are obtainable) or are Upgrades.
	private const string CollectibleQuery = """
		SELECT id, name, nickname, description, categoryName, subCategoryName
		FROM collectibles
		WHERE
			((categoryName IN ('Appearance', 'Customized Actions', 'Emotes', 'Mementos', 'Mounts', 'Non-Combat Pets', 'Tools') AND referenceId != 0) OR
			(categoryName = 'Allies' AND subCategoryName != 'Companions') OR
			(categoryName = 'Furnishings' AND subCategoryName = 'Houseguests') OR
			(categoryName = 'Upgrade')) OR
			id = 12990 -- Corrupted Indrik, doesn't fit above criteria but is collectible and has a page on the wiki
		""";

	private const string TemplateName = "Online Collectible Summary";
	#endregion

	#region Static Fields
	private static readonly HashSet<long> ExcludedIds =
	[
		271, // Gold Coast 1
		272, // Gold Coast 2
		273, // Gold Coast 3
		274, // Red Sail 1
		275, // Red Sail 2
		276, // Red Sail 3
		370, // Test 05 Default Idle
		371, // Test 06 Injured
		372, // Test 07 Goblin
		1156, // NOT IN USE
		1306, // NAME ME Summer Robe
		6017, // Summerset (inactive duplicate, give or take a few words)
		7864, // Antiquarian's Eye
		9369, // Prairie Dog (clearly a test/deprecated item, real is at 10626)
	];
	#endregion

	#region Fields
	private readonly Dictionary<long, Collectible> allCollectibles = [];
	private readonly Dictionary<string, List<string>> crateTiers = new(StringComparer.OrdinalIgnoreCase);
	private readonly TitleCollection knownUntracked;
	private string? blankPage;
	#endregion

	#region Constructors
	[JobInfo("Collectibles", "ESO Update")]
	public EsoCollectibles(JobManager jobManager)
		: base(jobManager)
	{
		var title = TitleFactory.FromUnvalidated(this.Site, jobManager.WikiInfo.ResultsPage + "/ESO Collectibles");
		this.SetTemporaryResultHandler(new PageResultHandler(title, false));
		this.StatusWriteLine("DON'T FORGET TO UPDATE MOD HEADER!");
		this.knownUntracked = new TitleCollection(this.Site)
		{
			"Online:Corrupted Indrik",
			"Online:Prong-Eared Forge Mouser",
		};
	}
	#endregion

	#region Public Override Properties
	public override string LogName => "ESO Collectibles";
	#endregion

	#region Protected Override Methods
	protected override string? GetDisambiguator(Collectible item) => item.SubCategory.Length == 0
		? CatToFileSubcat(item.CollectibleType) ?? item.CollectibleType
		: SubcatToSingular(item.SubCategory);

	protected override string GetEditSummary(Page page) => (page.Exists ? "Update" : "Create") + " collectible";

	protected override TitleDictionary<Collectible> GetExistingItems()
	{
		var retval = new TitleDictionary<Collectible>();
		var site = (UespSite)this.Site;
		var pages = site.GetMetaVariables(PageModules.None, false, "id");
		pages.GetBacklinks("Template:" + TemplateName, BacklinksTypes.EmbeddedIn);
		var untracked = new TitleCollection(this.Site);
		var dupes = new Dictionary<long, Title>();
		var warnings = new SortedSet<string>(StringComparer.Ordinal);
		foreach (var page in pages)
		{
			var variables = (VariablesPageModule)page.Custom[VariablesPageModule.PropertyName];
			var idText = variables.GetVariable("id");
			if (!long.TryParse(idText, NumberStyles.Integer, this.Site.Culture, out var id))
			{
				warnings.Add($"* Invalid id on page {page.Title}");
				continue;
			}

			if (!dupes.TryAdd(id, page.Title))
			{
				warnings.Add($"* Duplicate IDs on {dupes[id]} and {page.Title}.");
			}

			if (this.allCollectibles.TryGetValue(id, out var dbCollectible) &&
				!dbCollectible.Name.OrdinalEquals(page.Title.PageName) &&
				!dbCollectible.Name.OrdinalEquals(page.Title.LabelName()))
			{
				warnings.Add($"* Page name on wiki [[{page.Title}]] does not match database name {dbCollectible.Name}");
			}

			if (this.allCollectibles.Remove(id, out var item))
			{
				retval.Add(page.Title, item);
			}
			else if (!this.knownUntracked.Contains(page.Title))
			{
				untracked.Add(page.Title);
			}
		}

		var untrackedPages = untracked.Load();
		foreach (var page in untrackedPages)
		{
			var parser = new SiteParser(page);
			var text = $"* Page found on wiki but not in collectibles: {page.Title}";
			if (parser.FindTemplate(TemplateName) is TemplateNode template)
			{
				text += " -> " + template.GetValue("collectibletype") + '/' + template.GetValue("type");
			}

			warnings.Add(text);
		}

		this.WriteLine(string.Join('\n', warnings));
		this.Results?.Save(); // Premature save to wiki
		return retval;
	}

	protected override void GetExternalData()
	{
		this.StatusWriteLine("Getting collectibles from database");
		foreach (var item in Database.RunQuery(EsoLog.Connection, CollectibleQuery, CollectibleFromRow))
		{
			this.allCollectibles.Add(item.Id, item);
		}

		foreach (var id in ExcludedIds)
		{
			this.allCollectibles.Remove(id);
		}

		this.GetCrownCrates();
	}

	protected override TitleDictionary<Collectible> GetNewItems()
	{
		var retval = new TitleDictionary<Collectible>();
		var comparer = StringComparer.Ordinal;
		var dupes = this.allCollectibles.Values
			.GroupBy(c => c.Name, comparer)
			.Where(g => g.Skip(1).Any()) // => Count() > 1
			.Select(g => g.Key)
			.ToList();
		foreach (var item in this.allCollectibles.Values)
		{
			var titleText = item.Name;
			if (dupes.Contains(item.Name, comparer))
			{
				titleText += $" ({this.GetDisambiguator(item)})";
			}

			var title = TitleFactory.FromUnvalidated(this.Site[UespNamespaces.Online], titleText);
			retval.Add(title, item);
		}

		return retval;
	}

	protected override string GetNewPageText(Title title, Collectible item) => this.blankPage ??= this.LoadBlankPage();

	protected override void ItemPageLoaded(SiteParser parser, Collectible item)
	{
		var shouldUpdate = parser.Page.IsMissing || this.Clobber;
		if (shouldUpdate)
		{
			parser.ReplaceText(
				"<collectible name>",
				item.Name,
				StringComparison.Ordinal,
				ReplaceLocations.Comments | ReplaceLocations.Text);
		}

		if (parser.FindTemplate(TemplateName) is not TemplateNode template)
		{
			this.WriteLine($"* {{{{tl|{TemplateName}}}}} not found on page {parser.Page.Title}");
			return;
		}

		template.Update("collectibletype", CatToTemplateType(item.CollectibleType));
		if (shouldUpdate)
		{
			template.Update("description", item.Description);
			template.Update("id", item.Id.ToStringInvariant());
			template.Update("icon", $"<!--{item.IconName}-->");
			template.Update("image", $"<!--{item.ImageName}-->");
		}

		if (!parser.Page.Title.LabelName().OrdinalEquals(item.Name))
		{
			template.UpdateIfEmpty("titlename", item.Name);
		}

		if (template.Find("name") is ParameterNode nameParam &&
			nameParam.GetValueText(false).Length != 0)
		{
			template.RenameParameter("name", "nickname");
		}

		template.Update("nickname", item.NickName, ParameterFormat.OnePerLine, true);

		var typeVal = SubcatToSingular(item.SubCategory);
		if (typeVal.Length > 0)
		{
			template.Update("type", typeVal, ParameterFormat.OnePerLine, true);
		}

		if (template.GetValue("crate").OrdinalEquals("Unknown"))
		{
			template.Update("crate", string.Empty);
		}

		if (this.crateTiers.TryGetValue(item.Name, out var crateInfo))
		{
			for (var i = 0; i < crateInfo.Count; i++)
			{
				var crate = crateInfo[i];
				var crateName = "crate" + (i == 0 ? string.Empty : (i + 1).ToStringInvariant());
				template.Update(crateName, crate);
			}
		}

		if (item.Tier is not null)
		{
			template.Update("tier", item.Tier);
		}
	}
	#endregion

	#region Private Static Methods
	private static string CatToTemplateType(string category) => category switch
	{
		"Allies" => "Ally",
		"Non-Combat Pets" => "Pet",
		_ => category.TrimEnd('s')
	};

	private static string? CatToFileSubcat(string collectibleType) => collectibleType switch
	{
		"Customized Actions" => "action",
		"Emotes" => "emote",
		"Mementos" => "memento",
		"Mounts" => "mount",
		"Non-Combat Pets" => "pet",
		"Tools" => "tool",
		_ => null
	};

	private static Collectible CollectibleFromRow(IDataRecord row)
	{
		var id = (long)row["id"];
		var name = ReplacementData.CollectibleNameOverrides.GetValueOrDefault(id, (string)row["name"]);
		var collectibleType = (string)row["categoryName"];
		var subCategory = (string)row["subCategoryName"];
		var fileCategory = CatToFileSubcat(collectibleType) ?? SubcatToSingular(subCategory);
		fileCategory = fileCategory.OrdinalEquals("Hair Style")
			? "hairstyle"
			: fileCategory.ToLowerInvariant();
		return new Collectible(
			id: id,
			name: name,
			nickName: (string)row["nickname"],
			description: (string)row["description"],
			collectibleType: collectibleType,
			subCategory: subCategory,
			imageName: $"ON-{fileCategory}-{name}",
			iconName: $"ON-icon-{fileCategory}-{name}");
	}

	private static string SubcatToSingular(string subCategory) => subCategory switch
	{
		"" => string.Empty,
		"Nix-Oxen" => "Nix-Ox",
		"Personalities" => "Personality",
		"Stories" => "Story",
		"Undaunted Trophies" => "Undaunted Trophy",
		"Wolves" => "Wolf",
		_ => subCategory[^1] == 's' ? subCategory[0..^1] : subCategory
	};
	#endregion

	#region Private Methods
	private void GetCrownCrates()
	{
		PageCollection crownCrates = new(this.Site);
		crownCrates.GetCategoryMembers("Online-Crown Crates");
		crownCrates.Remove("Online:Crown Crates/Unknown");
		foreach (var crate in crownCrates)
		{
			this.ParseCrate(crate);
		}

		foreach (var value in this.crateTiers.Values)
		{
			value.Sort(StringComparer.Ordinal);
		}
	}

	private string LoadBlankPage()
	{
		var page = this.Site.LoadPage($"Template:{TemplateName}/Blank");
		if (page.IsMissing)
		{
			throw new InvalidOperationException("Blank Template not found.");
		}

		var extract = new SiteParser(page);
		var pre = extract.FindTemplate("Pre");
		if (pre?.Find(1)?.Value is not WikiNodeCollection value ||
			value.Count == 0 ||
			value[0] is not TagNode tag ||
			!tag.Name.OrdinalEquals("nowiki"))
		{
			throw new InvalidOperationException("Blank template not in expected format.");
		}

		var blankTemplate = GameInfo.Eso.ModHeader + tag.InnerText?.Trim();
		var version = EsoLog.LatestDBUpdate("minedItemSummary", true, false); // Prefix could be any valid table set.
		if (version.Pts)
		{
			blankTemplate = "{{Pre-Release}}" + blankTemplate;
		}

		return blankTemplate;
	}

	private void ParseCrate(Page crate)
	{
		SiteParser parser = new(crate);
		foreach (var template in parser.FindTemplates(this.Site, "ESO Crate Card List"))
		{
			foreach (var parameter in template.ParameterCluster(2))
			{
				var title = parameter[0].GetValueText(false);
				if (!this.crateTiers.TryGetValue(title, out var allTiers))
				{
					allTiers = [];
					this.crateTiers.Add(title, allTiers);
				}

				allTiers.Add(crate.Title.PageName.Replace("Crown Crates/", string.Empty, StringComparison.Ordinal));
			}
		}
	}
	#endregion
}