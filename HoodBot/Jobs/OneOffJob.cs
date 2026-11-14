namespace RobinHood70.HoodBot.Jobs;

using RobinHood70.Robby;
using RobinHood70.WikiCommon;

[method: JobInfo("One-Off Job")]
internal sealed class OneOffJob(JobManager jobManager) : EditJob(jobManager)
{
	#region Protected Override Methods
	protected override string GetEditSummary(Page page) => "Remove unwanted category";

	protected override void LoadPages() => this.Pages.GetCategoryMembers("Online-Furnishing Images-Library-Readable Literature", CategoryMemberTypes.File, false);

	protected override void PageLoaded(Page page) => page.Text = page.Text.Replace("[[Category:Online-Furnishing Images-Library-Literature]]\n", string.Empty);

	#endregion
}