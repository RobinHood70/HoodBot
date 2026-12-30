namespace RobinHood70.HoodBot.Jobs;

using System;
using System.Collections.Generic;
using System.Text;
using RobinHood70.CommonCode;
using RobinHood70.HoodBot.Jobs.JobModels;
using RobinHood70.Robby;
using RobinHood70.Robby.Design;
using RobinHood70.Robby.Parser;
using RobinHood70.WikiCommon.Parser;

internal sealed class SFCreatures : CreateOrUpdateJob<SFCreatures.Creature>
{
	#region Constructors
	[JobInfo("Creatures", "Starfield")]
	public SFCreatures(JobManager jobManager)
		: base(jobManager)
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
	}
	#endregion

	#region Protected Override Properties
	protected override string? GetDisambiguator(Creature item) => "creature";
	#endregion

	#region Protected Override Methods
	protected override string GetEditSummary(Page page) => "Create variant redirect"; // "Create/update creature page";

	protected override TitleDictionary<Creature> GetExistingItems() => [];

	protected override void GetExternalData()
	{
		// NOTE: This was a hasty conversion to the new format that just stuffs everything in GetExternalData(). If used again in the future, it should probably be separated into its proper GetExternal/GetExisting/GetNew components.
		this.StatusWriteLine("NEEDS UPDATED TO USE Npcs.csv (or have more info in fauna.csv)");
		var titleMap = this.GetTitleMap();
		var options = new CsvOptions { Encoding = Encoding.GetEncoding(1252) };
		var csv = new CsvFile(GameInfo.Starfield.ModFolder + "Fauna.csv", options);

		Creature? creature = null;
		foreach (var row in csv.ReadRows())
		{
			var name = row["Full"];
			if (!(creature?.Variants[0]["Full"]).OrdinalEquals(name))
			{
				creature = new Creature([]);
				if (!titleMap.TryGetValue(name, out var title))
				{
					title = TitleFactory.FromUnvalidated(this.Site, "Starfield:" + name);
				}

				this.Items.Add(title, creature);
			}

			creature!.Variants.Add(row);
		}
	}

	protected override TitleDictionary<Creature> GetNewItems() => [];

	protected override void ItemPageLoaded(SiteParser parser, Creature item)
	{
		if (parser.FindTemplate("Creature Summary") is TemplateNode template)
		{
			template.Remove("resp");
			template.Remove("typenamesp");
			template.RenameParameter("level", "difficulty");
			template.RenameParameter("levels", "difficulty");

			var typeValue = template.GetValue("type");
			if (typeValue != null && (typeValue.Length == 0 || typeValue.OrdinalEquals("Fauna")))
			{
				template.Remove("type");
			}

			if (item.Variants.Count < 2)
			{
				this.UpdateLoc(template, item);
				UpdateTemplate(template, item.Variants[0]);
			}
			else
			{
				var planets = new SortedSet<string>(StringComparer.Ordinal);
				foreach (var variant in item.Variants)
				{
					planets.Add(variant["Planet"]);
				}

				template.Update("planet", string.Join(", ", planets));
			}
		}

		if (parser.FindTemplate("Creature Variant") is null && item.Variants.Count > 1)
		{
			AddVariants(parser, item);
		}

		foreach (var variant in item.Variants)
		{
			var resource = variant["Resource"].Split(" (", 2, StringSplitOptions.None)[0];
			var redirectText =
				$"#REDIRECT [[Starfield:{variant["Name"]}#{variant["Planet"]}]]\n" +
				$"[[Category:Starfield-Creatures-{resource}]]\n" +
				"[[Category:Redirects to Broader Subjects]]";
			var redirect = this.Site.CreatePage($"Starfield:{variant["Name"]} ({variant["Planet"]})", redirectText);
			this.Pages.Add(redirect);
		}

		parser.UpdatePage();
	}
	#endregion

	#region Private Static Methods
	protected override string GetNewPageText(Title title, Creature item)
	{
		var sb = new StringBuilder();
		sb
			.Append("{{Creature Summary\n")
			.Append("|refid=\n")
			.Append("|baseid=\n")
			.Append("|planet=\n")
			.Append("|biomes=\n")
			.Append("|species=\n")
			.Append("|predation=\n")
			.Append("|image=\n")
			.Append("|imgdesc=\n")
			.Append("}}\n")
			.Append("{{NewLine}}\n")
			.Append("{{Stub|Fauna}}\n")
			;

		return sb.ToString();
	}

	private static void NoNone(TemplateNode template, string key, string value)
	{
		if (value.OrdinalEquals("None"))
		{
			template.Update(key, value);
		}
	}

	private static void UpdateTemplate(TemplateNode template, CsvRow row)
	{
		template.Update("baseid", row["FormID"]);
		//// template.Update("species", row["Race"]);
		template.Update("planet", row["Planet"]);
		template.Update("biomes", "\n* " + row["Biomes"].Replace(", ", "\n* ", StringComparison.Ordinal));
		template.Update("resource", row["Resource"].Split(" (", 2, StringSplitOptions.None)[0]);
		template.Update("temperament", row["Temperament"]);
		template.Update("harvest", row["Harvestable"]);
		template.Update("domesticable", row["Domesticable"]);
		template.Update("predation", row["Type"]);
		template.Update("difficulty", row["Difficulty"]);
		if (row["Health Mult"].Length > 0)
		{
			template.Update("health", row["Health Mult"][1..]);
		}

		template.Update("size", row["size"]);
		template.Update("diet", row["Diet"]);
		template.Update("schedule", row["Schedule"]);
		template.Update("combatstyle", row["Combat Style"]);
		NoNone(template, "abilities", row["Abilities"]);
		NoNone(template, "resistances", row["Resistances"]);
		NoNone(template, "weaknesses", row["Weaknesses"]);
		NoNone(template, "behavior", row["Behaviors"]);
	}
	#endregion

	#region Private Methods
	private static void AddVariants(SiteParser parser, Creature item)
	{
		var newNodes = new WikiNodeCollection(parser.Factory);
		var insertPos = parser.IndexOf<HeaderNode>(0);
		var stubTemplate = TitleFactory.FromTemplate(parser.Site, "Stub");
		if (insertPos == -1)
		{
			insertPos = parser.IndexOf<TemplateNode>(t => t.GetTitle(parser.Site) == stubTemplate);
			if (insertPos == -1)
			{
				insertPos = parser.Count;
			}

			newNodes.AddText("\n\n");
		}

		var header = parser.Factory.HeaderNodeFromParts(2, "Variants");
		newNodes.Add(header);
		newNodes.AddText("\n");
		foreach (var variant in item.Variants)
		{
			var template = parser.Factory.TemplateNodeFromParts("Creature Variant");
			UpdateTemplate(template, variant);
			newNodes.Add(template);
			newNodes.AddText("\n");
		}

		parser.InsertRange(insertPos, newNodes);
	}

	private Dictionary<string, Title> GetTitleMap()
	{
		var titleMap = new Dictionary<string, Title>(StringComparer.Ordinal);
		var existing = new PageCollection(this.Site);
		existing.GetBacklinks("Template:Creature Summary");
		foreach (var page in existing)
		{
			var parser = new SiteParser(page);
			var template = parser.FindTemplate("Creature Summary");
			if (template is not null)
			{
				var name = template.GetValueText("titlename", true) ?? page.Title.LabelName();
				if (!titleMap.TryAdd(name, page.Title))
				{
					titleMap.Add(page.Title.PageName, page.Title);
				}
			}
		}

		return titleMap;
	}

	private void UpdateLoc(TemplateNode template, Creature item)
	{
		// Remove loc if it's a link and duplicates planet
		if (template.Find("loc") is ParameterNode loc && loc.Value.Count == 2 &&
			loc.Value[0] is LinkNode linkNode)
		{
			var link = SiteLink.FromLinkNode(this.Site, linkNode);
			foreach (var row in item.Variants)
			{
				if (link.Text.OrdinalICEquals(row["Planet"]))
				{
					template.Remove("loc");
					break;
				}
			}
		}
	}
	#endregion

	#region Internal Records
	internal sealed record Creature(List<CsvRow> Variants);
	#endregion
}