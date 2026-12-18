namespace RobinHood70.HoodBot.Uesp;

using System.Collections.Generic;
using RobinHood70.WallE.Base;

internal class VariablesInput : IPropertyInput, ILimitableInput, IGeneratorInput
{
	#region Public Properties
	public int Limit { get; set; }

	public int MaxItems { get; set; }

	public IEnumerable<string>? Sets { get; set; }

	public IEnumerable<string>? Variables { get; set; }
	#endregion
}