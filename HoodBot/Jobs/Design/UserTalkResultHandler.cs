namespace RobinHood70.HoodBot.Jobs.Design;

using System;
using System.Diagnostics.CodeAnalysis;
using RobinHood70.Robby;

/// <summary>Implements the <see cref="ResultHandler" /> class and saves results to a new section of a user's talk page.</summary>
/// <seealso cref="ResultHandler" />
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Optional component")]
internal sealed class UserTalkResultHandler : ResultHandler
{
	#region Fields
	private readonly string botTalkSummary;
	private readonly User user;
	#endregion

	#region Constructors

	/// <summary>Initializes a new instance of the <see cref="UserTalkResultHandler"/> class.</summary>
	/// <param name="user">The user whose talk page should be added to.</param>
	public UserTalkResultHandler(User user)
		: base(user?.Title.Site.Culture)
	{
		ArgumentNullException.ThrowIfNull(user);
		this.user = user;
		this.botTalkSummary = this.ResourceManager.GetString("BotJobNotice", this.Culture) ?? this.DefaultText;
	}
	#endregion

	#region Public Override Methods

	/// <inheritdoc/>
	public override void Save()
	{
		if (this.StringBuilder.Length > 0)
		{
			this.user.NewTalkPageMessage(this.Description, this.StringBuilder.ToString(), this.botTalkSummary);
		}
	}
	#endregion
}