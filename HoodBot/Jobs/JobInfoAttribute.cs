namespace RobinHood70.HoodBot.Jobs;

using System;
using System.Collections.Generic;

[AttributeUsage(AttributeTargets.Constructor)]
internal sealed class JobInfoAttribute(string name, params string[] groups) : Attribute
{
	#region Public Properties
	public IReadOnlyList<string> Groups { get; } = groups;

	public string Name { get; } = name;
	#endregion
}