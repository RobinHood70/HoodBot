namespace RobinHood70.HoodBot.Jobs.JobModels;

using System;
using System.Collections.ObjectModel;

internal class BladesCodeLineCollection : KeyedCollection<string, BladesCodeLine>
{
	protected override string GetKeyForItem(BladesCodeLine item) => (item ?? throw new ArgumentNullException(nameof(item))).Name;
}