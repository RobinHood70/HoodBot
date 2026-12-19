namespace RobinHood70.HoodBot.Jobs.JobModels;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using RobinHood70.CommonCode;
using RobinHood70.HoodBot.Uesp;
using RobinHood70.Robby;
using RobinHood70.Robby.Design;
using RobinHood70.WikiCommon;
using RobinHood70.WikiCommon.Parser;

internal delegate void ParameterReplacer(Page page, TemplateNode template);

internal sealed class ParameterReplacers
{
	#region Fields
	private readonly Site site;
	private readonly List<ParameterReplacer> generalReplacers = [];
	private readonly TitleDictionary<Title> globalUpdates;
	private readonly Dictionary<Title, List<ParameterReplacer>> templateReplacers = [];
	#endregion

	// TODO: Create tags similar to JobInfo that'll tag each method with the site and template it's designed for, so AddAllReplacers can be programmatic rather than a manual list.
	#region Constructors
	internal ParameterReplacers(Site site, TitleDictionary<Title> linkUpdates)
	{
		ArgumentNullException.ThrowIfNull(site);
		ArgumentNullException.ThrowIfNull(linkUpdates);
		this.site = site;
		this.globalUpdates = linkUpdates;
		this.AddGeneralReplacers(this.GenericIcon, this.GenericImage);
		this.AddTemplateReplacers("Basic NPC Summary", this.BasicNpc);
		this.AddTemplateReplacers("Book Link", this.PageNameFirst);
		this.AddTemplateReplacers("Bullet Link", this.BulletLink);
		this.AddTemplateReplacers("Cat Footer", this.CatFooter);
		this.AddTemplateReplacers("Cite Book", this.DefaultLoreFirst);
		this.AddTemplateReplacers("Edit Link", this.FullPageNameFirst);
		this.AddTemplateReplacers("ESO Antiquity Furnishing", this.EsoAntiquityReplacer);
		this.AddTemplateReplacers("ESO Set List", this.PageNameAllNumeric);
		this.AddTemplateReplacers("ESO Sets With", this.EsoSetsWith);
		this.AddTemplateReplacers("Furnishing Crafting Entry", this.FurnishingLink);
		this.AddTemplateReplacers("Furnishing General Entry", this.PageNameFirst);
		this.AddTemplateReplacers("Furnishing Link", this.FurnishingLink);
		this.AddTemplateReplacers("Furnishing Luxury Entry", this.FurnishingLink);
		this.AddTemplateReplacers("Furnishing Recipe Link", this.FurnishingLink);
		this.AddTemplateReplacers("Furnishing Recipe Short", this.FurnishingLink);
		this.AddTemplateReplacers("Game Book", this.GameBookGeneral);
		this.AddTemplateReplacers("Icon", this.Icon);
		this.AddTemplateReplacers("Lore Entry", this.GenericImage);
		this.AddTemplateReplacers("Lore Link", this.LoreFirst);
		this.AddTemplateReplacers("Multiple Images", this.MultipleImages);
		this.AddTemplateReplacers("NPC Summary", this.NpcSummary);
		this.AddTemplateReplacers("Online Furnishing Antiquity/Row", this.AntiquityRow);
		this.AddTemplateReplacers("Online Furnishing Summary", this.GenericImage);
		this.AddTemplateReplacers("Online NPC Summary", this.EsoNpc);
		this.AddTemplateReplacers("Pages In Category", this.CategoryFirst);
		this.AddTemplateReplacers("Quest Header", this.GenericIcon);
		this.AddTemplateReplacers("Quest Link", this.PageNameFirst);
		this.AddTemplateReplacers("Soft Redirect", this.FullPageNameFirst);
	}
	#endregion

	#region Private Properties
	private UespNamespaceList NamespaceList => field ??= new UespNamespaceList(this.site);
	#endregion

	#region Public Methods
	public void AddGeneralReplacers(params ParameterReplacer[] replacers)
	{
		foreach (var replacer in replacers)
		{
			this.generalReplacers.Add(replacer);
		}
	}

	public void AddTemplateReplacers(string name, params ParameterReplacer[] replacers)
	{
		var title = TitleFactory.FromTemplate(this.site, name);
		if (!this.templateReplacers.TryGetValue(title, out var currentReplacers))
		{
			currentReplacers = [];
			this.templateReplacers.Add(title, currentReplacers);
		}

		foreach (var replacer in replacers)
		{
			currentReplacers.Add(replacer);
		}
	}

	public string? GetPageNameReplaceValue(Namespace ns, string? paramValue)
	{
		/* var title2 = TitleFactory.FromUnvalidated(ns, param.Value.ToValue());
		var rep2 = this.replacements.TryGetValue(title2, out var replacement2);
		var ns2 = rep2 ? replacement2.To.Namespace : null; */
		if (paramValue is not null)
		{
			var findTitle = TitleFactory.FromUnvalidated(ns, paramValue);
			if (this.globalUpdates.TryGetValue(findTitle, out var target))
			{
				if (target.Namespace == ns)
				{
					return target.PageName;
				}
			}
		}

		return null;
	}

	public void PageNameReplace(Namespace ns, ParameterNode? param)
	{
		/* var title2 = TitleFactory.FromUnvalidated(ns, param.Value.ToValue());
		var rep2 = this.replacements.TryGetValue(title2, out var replacement2);
		var ns2 = rep2 ? replacement2.To.Namespace : null; */
		if (param is not null &&
			this.GetPageNameReplaceValue(ns, param.GetValueText(false)) is string newValue)
		{
			param.SetValue(newValue, ParameterFormat.Copy);
		}
	}

	public void ReplaceAll(Page page, TemplateNode template)
	{
		ArgumentNullException.ThrowIfNull(template);
		foreach (var action in this.generalReplacers)
		{
			action(page, template);
		}

		if (this.templateReplacers.TryGetValue(template.GetTitle(page.Site), out var replacementActions))
		{
			foreach (var action in replacementActions)
			{
				action(page, template);
			}
		}
	}
	#endregion

	#region Private Methods
	private void AntiquityRow(Page page, TemplateNode template)
	{
		var nameParam = template.Find("name", "1");
		var name = nameParam is null
			? page.Title.PageName
			: nameParam.GetValueText(false);
		this.GenericIconWithDefault(page, template, $"ON-icon-lead-{name}.png");
	}

	private void BasicNpc(Page page, TemplateNode template)
	{
		if (this.NamespaceList.FromTitle(page.Title) is UespNamespace nsPage)
		{
			this.PageNameReplace(nsPage.Parent, template.Find("race"));
		}
	}

	private void BulletLink(Page page, TemplateNode template)
	{
		ArgumentNullException.ThrowIfNull(page);
		ArgumentNullException.ThrowIfNull(template);
		if ((template.Find(1) ?? template.Find("link")) is not ParameterNode link)
		{
			return;
		}

		var nsParam = template.Find("ns_base", "ns_id");
		if (this.NamespaceList.GetNsBase(nsParam?.GetValueText(false), page.Title) is not UespNamespace oldNs)
		{
			return;
		}

		var oldTitle = link.GetValueText(false);
		var searchTitle = TitleFactory.FromUnvalidated(page.Site, oldNs.Full + oldTitle);
		if (!this.globalUpdates.TryGetValue(searchTitle, out var toTitle))
		{
			return;
		}

		link.SetValue(toTitle.PageName, ParameterFormat.Copy);
		if (this.NamespaceList.FromTitle(toTitle) is not UespNamespace newNs || !oldNs.Id.OrdinalEquals(newNs.Id))
		{
			return;
		}

		if (!newNs.Id.OrdinalEquals(oldNs.Id))
		{
			if (nsParam == null)
			{
				template.Add("ns_base", newNs.Id);
			}
			else
			{
				nsParam.SetValue(newNs.Id, ParameterFormat.Copy);
			}
		}

		if (toTitle == newNs.MainPage)
		{
			template.Add("altname", oldTitle);
		}
	}

	private void CategoryFirst(Page page, TemplateNode template) => this.PageNameReplace(page.Site[MediaWikiNamespaces.Category], template.Find(1));

	private void CatFooter(Page page, TemplateNode template)
	{
		foreach (var param in template.FindAll("Prev", "Prev2", "Next", "Next2", "Conc", "Up"))
		{
			this.PageNameReplace(page.Site[UespNamespaces.Category], param);
		}
	}

	private void EsoAntiquityReplacer(Page page, TemplateNode template) => this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("img"));

	private void EsoNpc(Page page, TemplateNode template)
	{
		var nsOnline = page.Site[UespNamespaces.Online];
		this.PageNameReplace(nsOnline, template.Find("condition"));
		this.PageNameReplace(nsOnline, template.Find("race"));
		if (template.Find("sells") is ParameterNode sellsParam)
		{
			// Note that anything that translates to "Misc Vendors" in the template can't be handled here, as the parameter values overlap.
			var sellsPlural = sellsParam.GetValueText(false);
			sellsPlural = sellsPlural switch
			{
				"Armsman" => "Armsmen",
				"Chef & Brewer" => "Chefs & Brewers",
				"Magus" => "Magi",
				_ => sellsPlural + 's',
			};

			if (this.GetPageNameReplaceValue(nsOnline, sellsPlural) is string newValue)
			{
				newValue = newValue switch
				{
					"Armsmen" => "Armsman",
					"Chefs & Brewers" => "Chef & Brewer",
					"Magi" => "Magus",
					_ => newValue[^1] == 's' ? newValue[..^1] : newValue,
				};

				sellsParam.SetValue(newValue, ParameterFormat.Copy);
			}
		}
	}

	private void EsoSetsWith(Page page, TemplateNode template)
	{
		// Note: this code underwent significant rewrites to handle duplicates but has not been tested.
		var existing = new HashSet<string>(StringComparer.Ordinal);
		for (var i = 0; i < template.Parameters.Count; i++)
		{
			var parameter = template.Parameters[i];
			if (!parameter.IsNumeric())
			{
				continue;
			}

			var value = parameter.GetValueText(false);
			Title from = TitleFactory.FromUnvalidated(this.site.Namespaces[MediaWikiNamespaces.Category], "Online-Sets with " + value);
			if (this.globalUpdates.TryGetValue(from, out var to) && from.Namespace == to.Namespace)
			{
				value = to.PageName.Replace("Online-Sets with ", string.Empty, StringComparison.Ordinal);
				parameter.SetValue(value, ParameterFormat.Copy);
			}

			// Remove value if it's now a duplicate.
			if (!existing.Add(value))
			{
				template.Parameters.RemoveAt(i);
			}
		}
	}

	private void FullPageNameFirst(Page page, TemplateNode template) => this.FullPageNameReplace(page, template.Find(1));

	private void FullPageNameReplace([NotNull] Page page, ParameterNode? param)
	{
		ArgumentNullException.ThrowIfNull(page);
		if (param != null
			&& TitleFactory.FromUnvalidated(page.Site, param.GetValueText(false)) is var from
			&& this.globalUpdates.TryGetValue(from, out var to))
		{
			param.SetValue(to.Namespace.DecoratedName() + to.PageName, ParameterFormat.Copy);
		}
	}

	private void FurnishingLink(Page page, TemplateNode template) => this.FurnishingLinkReplace(template.Find(1));

	private void FurnishingLinkReplace(ParameterNode? param)
	{
		if (param != null)
		{
			this.PageNameReplace(this.site[UespNamespaces.Online], param);
			/* var name = "ON-furnishing-" + param.Value.ToValue() + ".jpg";
			if (TitleFactory.FromUnvalidated(this.site, MediaWikiNamespaces.File, name) is var title
				&& this.replacements.TryGetValue(title, out var replacement)
				&& replacement.To is Title toLink)
			{
				var newValue = toLink.PageName
					.Replace("-item-", "-", StringComparison.Ordinal)
					.Replace("ON-furnishing-", string.Empty, StringComparison.Ordinal)
					.Replace(".jpg", string.Empty, StringComparison.Ordinal);
				param.SetValue(newValue, ParameterFormat.Copy);
				return;
			}

			name = "ON-item-furnishing-" + param.Value.ToValue() + ".jpg";
			if (TitleFactory.FromUnvalidated(this.site, MediaWikiNamespaces.File, name) is var title2
				&& this.replacements.TryGetValue(title2, out var replacement2)
				&& replacement2.To is Title toLink2)
			{
				var newValue = toLink2.PageName
					.Replace("-item-", "-", StringComparison.Ordinal)
					.Replace("ON-furnishing-", string.Empty, StringComparison.Ordinal)
					.Replace(".jpg", string.Empty, StringComparison.Ordinal);
				param.SetValue(newValue, ParameterFormat.Copy);
			} */
		}
	}

	private void GameBookGeneral(Page page, TemplateNode template) => this.PageNameReplace(page.Site[UespNamespaces.Lore], template.Find("lorename"));

	private void GenericIcon(Page page, TemplateNode template) => this.PageNameReplace(page.Site[UespNamespaces.File], template.Find("icon"));

	private void GenericIconWithDefault(Page page, TemplateNode template, string defaultValue)
	{
		var param = template.Find("icon");
		var addedDefault = false;
		if (param is null)
		{
			defaultValue = defaultValue.Replace("{{PAGENAME}}", page.Title.PageName, StringComparison.Ordinal);
			param = template.Add("icon", defaultValue);
			addedDefault = true;
		}

		this.PageNameReplace(this.site[MediaWikiNamespaces.File], param);
		if (addedDefault && param.GetValueText(true).OrdinalEquals(defaultValue))
		{
			template.Remove("icon");
		}
	}

	private void GenericImage(Page page, TemplateNode template)
	{
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("img"));
	}

	private void Icon(Page page, TemplateNode template)
	{
		var nsParam = template.Find("ns_base", "ns_id");
		if (this.NamespaceList.GetNsBase(nsParam?.GetValueText(false), page.Title) is UespNamespace oldNs)
		{
			var iconName = UespFunctions.IconAbbreviation(oldNs, template);
			var title = TitleFactory.FromUnvalidated(this.site[MediaWikiNamespaces.File], iconName);
			if (this.globalUpdates.TryGetValue(title, out var toTitle))
			{
				var (_, abbr, name, _) = UespFunctions.AbbreviationFromIconName(this.NamespaceList, toTitle.PageName);
				if (template.Find(1) is ParameterNode param1 &&
					template.Find(2) is ParameterNode param2)
				{
					param1.SetValue(abbr, ParameterFormat.Copy);
					param2.SetValue(name, ParameterFormat.Copy);
				}
			}
		}
	}

	private void DefaultLoreFirst(Page page, TemplateNode template)
	{
		var nsParam = template.Find("ns_base", "ns_id");
		var baseName = nsParam?.GetValueText(false) ?? "Lore";
		var nsBase = this.NamespaceList[baseName];
		if (template.Find(1) is not ParameterNode pageNameParam ||
			!this.globalUpdates.TryGetValue(nsBase.GetTitle(pageNameParam.GetValueText(false)), out var target) ||
			this.NamespaceList.FromTitle(target) is not UespNamespace targetNsBase)
		{
			return;
		}

		pageNameParam.SetValue(target.PageName, ParameterFormat.Verbatim);
		if (!targetNsBase.Base.OrdinalEquals("Lore") && !nsBase.Id.OrdinalEquals(targetNsBase.Id))
		{
			if (nsParam is not null)
			{
				nsParam.SetValue(targetNsBase.Id, ParameterFormat.Copy);
			}
			else
			{
				template.Add("ns_base", targetNsBase.Id);
			}
		}
	}

	private void LoreFirst(Page page, TemplateNode template) => this.PageNameReplace(page.Site[UespNamespaces.Lore], template.Find(1));

	private void MultipleImages(Page page, TemplateNode template)
	{
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image1"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image2"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image3"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image4"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image5"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image6"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image7"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image8"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image9"));
		this.PageNameReplace(page.Site[MediaWikiNamespaces.File], template.Find("image10"));
	}

	private void NpcSummary(Page page, TemplateNode template)
	{
		if (this.NamespaceList.FromTitle(page.Title) is UespNamespace nsPage)
		{
			this.PageNameReplace(nsPage.Parent, template.Find("race"));
		}
	}

	private void PageNameAllNumeric(Page page, TemplateNode template)
	{
		foreach (var (_, param) in template.GetNumericParameters())
		{
			var from = page.Title.WithPageName(param.GetValueText(false));
			if (this.globalUpdates.TryGetValue(from, out var to) && from.Namespace == to.Namespace)
			{
				param.SetValue(to.PageName, ParameterFormat.Copy);
			}
		}
	}

	private void PageNameFirst(Page page, TemplateNode template) => this.PageNameReplace(page.Title.Namespace, template.Find(1));
	#endregion
}