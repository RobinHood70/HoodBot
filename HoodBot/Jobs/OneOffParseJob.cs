namespace RobinHood70.HoodBot.Jobs;

using System.Collections.Generic;
using System.Diagnostics;
using RobinHood70.Robby;
using RobinHood70.Robby.Parser;
using RobinHood70.WikiCommon;
using RobinHood70.WikiCommon.Parser;

[method: JobInfo("One-Off Parse Job")]
internal sealed class OneOffParseJob(JobManager jobManager) : ParsedPageJob(jobManager)
{
	#region Protected Override Methods
	protected override string GetEditSummary(Page page) => "Renommer les modèles pour plus d'uniformité";

	protected override void LoadPages() => this.Pages.GetBacklinks("Template:Online File", BacklinksTypes.EmbeddedIn, true, CommonCode.Filter.Exclude, MediaWikiNamespaces.File);

	protected override void ParseText(SiteParser parser)
	{
		Debug.WriteLine(parser.Title);
		foreach (var template in parser.FindTemplates("Online File"))
		{
			var clustered = template.ParameterCluster(2);
			foreach (var paramSet in clustered)
			{
				var strings = new List<string>();
				foreach (var param in paramSet)
				{
					strings.Add(param.ToRaw());
				}

				Debug.WriteLine($"{string.Join('\t', strings)}");
			}
		}
	}
	#endregion
}