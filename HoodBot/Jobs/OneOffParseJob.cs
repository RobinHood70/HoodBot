namespace RobinHood70.HoodBot.Jobs;

using RobinHood70.Robby;
using RobinHood70.Robby.Parser;
using RobinHood70.WikiCommon;
using RobinHood70.WikiCommon.Parser;

[method: JobInfo("One-Off Parse Job")]
internal sealed class OneOffParseJob(JobManager jobManager) : ParsedPageJob(jobManager)
{
	#region Protected Override Methods
	protected override string GetEditSummary(Page page) => "Renommer les modèles pour plus d'uniformité";

	protected override void LoadPages()
	{
		this.Pages.GetCategoryMembers("Tamriel Data-Book Images", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Armor", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Books", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Clothing", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Effects", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Ingredients", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Lights", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Miscellaneous", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Potions", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Tools", CategoryMemberTypes.File, null, null, false);
		this.Pages.GetCategoryMembers("Tamriel Data-Icons-Weapons", CategoryMemberTypes.File, null, null, false);
	}

	protected override void ParseText(SiteParser parser)
	{
		foreach (var template in parser.TemplateNodes)
		{
			if (template.GetTitle(this.Site).PageNameEquals("Public Domain"))
			{
				template.SetTitle("Tamriel Data Copyright");
			}
		}
	}
	#endregion
}