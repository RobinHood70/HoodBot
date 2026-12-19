namespace RobinHood70.HoodBot.Jobs;

using RobinHood70.Robby;
using RobinHood70.Robby.Parser;
using RobinHood70.WikiCommon;
using RobinHood70.WikiCommon.Parser;

[method: JobInfo("One-Off Job")]
internal sealed class OneOffJob(JobManager jobManager) : WikiJob(jobManager, JobType.ReadOnly)
{
	protected override void Main()
	{
		var pages = new PageCollection(this.Site);
		pages.GetBacklinks("Template:ALT-header", BacklinksTypes.EmbeddedIn);
		pages.GetBacklinks("Template:CON-header", BacklinksTypes.EmbeddedIn);
		pages.GetBacklinks("Template:DES-header", BacklinksTypes.EmbeddedIn);
		pages.GetBacklinks("Template:ILL-header", BacklinksTypes.EmbeddedIn);
		pages.GetBacklinks("Template:MYS-header", BacklinksTypes.EmbeddedIn);
		pages.GetBacklinks("Template:RES-header", BacklinksTypes.EmbeddedIn);
		pages.Sort();
		foreach (var page in pages)
		{
			var parser = new SiteParser(page);
			var sections = parser.ToSections(2);
			if (sections.FindFirst("Spells") is null)
			{
				continue;
			}

			if (sections[0].Content.FindTemplate(this.Site, "Creature Summary") is not null)
			{
				continue;
			}

			if (sections[0].Content.FindTemplate(this.Site, "NPC Summary") is not TemplateNode template)
			{
				this.WriteLine($"* [[{page.Title}]] does not have the template.");
				continue;
			}

			var spells = template.Find("spell");
			if (ParameterNode.IsNullOrWhitespace(spells))
			{
				this.WriteLine($"* [[{page.Title}]] has no spell parameter or it's blank.");
			}
		}
	}
}