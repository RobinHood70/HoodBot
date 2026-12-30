using System.Linq;

namespace RobinHood70.HoodBot.Jobs;

using System;
using System.Collections.Generic;
using System.Text;
using RobinHood70.CommonCode;
using RobinHood70.HoodBot.Jobs.JobModels;
using RobinHood70.HoodBot.Uesp;
using RobinHood70.Robby;
using RobinHood70.Robby.Design;
using RobinHood70.Robby.Parser;
using RobinHood70.WikiCommon.Parser;

internal sealed class SFWeapons : CreateOrUpdateJob<List<SFWeapons.Weapon>>
{
	#region Constructors
	[JobInfo("Weapons", "Starfield")]
	public SFWeapons(JobManager jobManager)
		: base(jobManager)
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
	}
	#endregion

	#region Protected Override Properties
	protected override string? GetDisambiguator(List<Weapon> item) => "weapon";
	#endregion

	#region Protected Override Methods
	protected override string GetEditSummary(Page page) => "Create weapon page";

	protected override TitleDictionary<List<Weapon>> GetExistingItems() => [];

	protected override void GetExternalData()
	{
		// NOTE: This was a hasty conversion to the new format that just stuffs everything in GetExternalData(). If used again in the future, it should probably be separated into its proper GetExternal/GetExisting/GetNew components.
		var options = new CsvOptions() { Encoding = Encoding.GetEncoding(1252) };
		using var csv = new CsvDataReader(GameInfo.Starfield.ModFolder + "Weapons.csv", options);

		var nameIndex = csv.GetOrdinal("Name");
		var formIdIndex = csv.GetOrdinal("FormId");
		var edidIndex = csv.GetOrdinal("EditorId");
		var weightIndex = csv.GetOrdinal("Weight");
		var valueIndex = csv.GetOrdinal("Value");
		var ammoIndex = csv.GetOrdinal("Ammo");
		var magSizeIndex = csv.GetOrdinal("MagSize");
		while (csv.Read())
		{
			var name = csv.GetString(nameIndex);
			if (name.Length > 0)
			{
				var title = TitleFactory.FromUnvalidated(this.Site, "Starfield:" + name);
				if (!this.Items.TryGetValue(title, out var itemList))
				{
					itemList = [];
					this.Items.Add(title, itemList);
				}

				itemList.Add(new Weapon(
					name,
					csv.GetString(formIdIndex),
					csv.GetString(edidIndex),
					csv.GetString(weightIndex),
					csv.GetString(valueIndex),
					csv.GetString(ammoIndex),
					csv.GetString(magSizeIndex)));
			}
		}
	}

	protected override TitleDictionary<List<Weapon>> GetNewItems() => [];

	protected override string GetNewPageText(Title title, List<Weapon> item)
	{
		var sb = new StringBuilder();
		foreach (var row in item)
		{
			BuildTemplate(sb, row);
		}

		if (sb.Length > 0)
		{
			sb.Remove(0, 14);
		}

		return $$$"""
			{{Trail|Items|Weapons}}{{{sb}}}

			The [[{{{title.FullPageName()}}}|]] is a [[Starfield:Weapons|weapon]].

			{{Starfield Weapons}}
			{{Stub|Weapon}}
			""";
	}

	protected override void ItemPageLoaded(SiteParser parser, List<Weapon> item)
	{
		ArgumentNullException.ThrowIfNull(parser);
		ArgumentNullException.ThrowIfNull(item);

		// Currently designed for insert only, no updating. Template code has to be duplicated here as well as on NewPageText so that it passes validity checks but also handles insertion correctly.
		var insertPos = parser.LastIndexOf<TemplateNode>(t => t.GetTitle(parser.Site) == "Template:Item Summary");
		if (insertPos == -1)
		{
			throw new InvalidOperationException("Item Summary template not found.");
		}

		insertPos++;
		foreach (var weapon in item.Where(row => FindMatchingTemplate(parser, row) is null))
		{
			var sb = new StringBuilder();
			BuildTemplate(sb, weapon);
			var text = sb.ToString();
			var newNodes = parser.Parse(text);
			parser.InsertRange(insertPos, newNodes);
			insertPos += newNodes.Count;
		}
	}
	#endregion

	#region Private Static Methods
	private static void BuildTemplate(StringBuilder sb, Weapon item) => sb
		.Append("\n\n{{NewLine}}\n")
		.Append("{{Item Summary\n")
		.Append($"|objectid={UespFunctions.FixFormId(item.FormId)}\n")
		.Append($"|editorid={item.EditorId}\n")
		.Append("|type={{Huh}}\n")
		.Append("|image=\n")
		.Append("|imgdesc=\n")
		.Append($"|weight={item.Weight}\n")
		.Append($"|value={item.Value}\n")
		.Append("|physicalw={{Huh}}\n")
		.Append($"|ammo={item.Ammo}\n")
		.Append($"|capacity={item.MagSize}\n")
		.Append("|firerate={{Huh}}\n")
		.Append("|range={{Huh}}\n")
		.Append("|accuracy={{Huh}}\n")
		.Append("|mods={{Huh}}\n")
		.Append("}}");

	private static TemplateNode? FindMatchingTemplate(SiteParser parser, Weapon weapon)
	{
		var templates = parser.FindTemplates("Item Summary");
		foreach (var template in templates)
		{
			var edid = template.GetValue("editorid")?.Trim();
			if (edid.OrdinalICEquals(weapon.EditorId))
			{
				return template;
			}
		}

		return null;
	}
	#endregion

	#region Private Records
	internal sealed record Weapon(
		string Name,
		string FormId,
		string EditorId,
		string Weight,
		string Value,
		string Ammo,
		string MagSize);
	#endregion
}