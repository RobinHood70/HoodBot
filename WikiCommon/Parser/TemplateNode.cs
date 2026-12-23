namespace RobinHood70.WikiCommon.Parser;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using RobinHood70.CommonCode;
using RobinHood70.WikiCommon.Properties;

// TODO: Expand class to handle numbered parameters better (or at all, in cases like Remove).

/// <summary>Represents a template call.</summary>
public class TemplateNode : ITitleNode, IWikiNode
{
	#region Constructors

	/// <summary>Initializes a new instance of the <see cref="TemplateNode"/> class.</summary>
	/// <param name="factory">The factory to use when creating new nodes (must match the <paramref name="parameters"/> factory).</param>
	/// <param name="title">The title.</param>
	/// <param name="parameters">The parameters.</param>
	public TemplateNode([NotNull, ValidatedNotNull] IWikiNodeFactory factory, IEnumerable<IWikiNode> title, IList<ParameterNode> parameters)
	{
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentNullException.ThrowIfNull(title);
		ArgumentNullException.ThrowIfNull(parameters);
		this.Factory = factory;
		this.TitleNodes = new WikiNodeCollection(factory, title);
		this.Parameters = parameters;
		foreach (var parameter in parameters)
		{
			if (parameter.Factory != factory)
			{
				throw new InvalidOperationException(Resources.FactoriesMustMatch);
			}
		}
	}
	#endregion

	#region Public Properties

	/// <inheritdoc/>
	public IWikiNodeFactory Factory { get; }

	/// <inheritdoc/>
	public IEnumerable<WikiNodeCollection> NodeCollections
	{
		get
		{
			yield return this.TitleNodes;
			foreach (var parameter in this.Parameters)
			{
				foreach (var nodeCollection in parameter.NodeCollections)
				{
					yield return nodeCollection;
				}
			}
		}
	}

	/// <summary>Gets the parameters.</summary>
	/// <value>The parameters.</value>
	public IList<ParameterNode> Parameters { get; }

	/// <inheritdoc/>
	public WikiNodeCollection TitleNodes { get; }
	#endregion

	#region Public Methods

	/// <summary>Accepts a visitor to process the node.</summary>
	/// <param name="visitor">The visiting class.</param>
	public void Accept(IWikiNodeVisitor visitor) => visitor?.Visit(this);

	/// <summary>Adds a new parameter to the this. Copies the format of the previous named parameter, if there is one, then adds the parameter after it.</summary>
	/// <param name="name">The name of the parameter to add.</param>
	/// <param name="value">The value of the parameter to add.</param>
	/// <returns>The added parameter.</returns>
	public ParameterNode Add(string name, string value) => this.Add(name, value, ParameterFormat.Copy);

	/// <summary>Adds a new parameter to the this. Optionally, copies the format of the previous named parameter, if there is one, then adds the parameter after it.</summary>
	/// <param name="name">The name of the parameter to add.</param>
	/// <param name="value">The value of the parameter to add.</param>
	/// <param name="paramFormat">The type of formatting to apply to the parameter value.</param>
	/// <returns>The added parameter.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the parameter is not found.</exception>
	public ParameterNode Add(string? name, string value, ParameterFormat paramFormat)
	{
		// TODO: Needs rewrite using ParameterNode.SetValue
		ParameterNode retval;
		if (name is not null && this.Find(name) is not null)
		{
			throw new InvalidOperationException(Globals.CurrentCulture(Resources.ParameterExists, name));
		}

		value = ParameterNode.TrimValue(value, paramFormat);
		if (paramFormat == ParameterFormat.Copy &&
			this.FindCopyParameter(name is null) is var index &&
			index != -1)
		{
			var previous = this.Parameters[index];
			retval = this.Factory.ParameterNodeFromOther(previous, name, value);
			this.Parameters.Insert(index + 1, retval);
			var copyNode = index == 0
				? this.TitleNodes
				: this.Parameters[index - 1].Value;
			var embedded = EmbeddedValue.FindWhitespace(copyNode.ToValue());
			if (embedded.After.Length > 0)
			{
				// In the event that parameters are indented but trailing }} isn't, this will ensure that the formatting is as expected instead of added parameters being flush with the }}.
				previous.Value.TrimEnd();
				previous.Value.AddText(embedded.After);
			}

			return retval;
		}

		if (paramFormat is ParameterFormat.OnePerLine or ParameterFormat.PackedTrail)
		{
			if (this.Parameters.Count == 0)
			{
				this.TitleNodes.TrimEnd();
				this.TitleNodes.AddText("\n");
			}
			else
			{
				var previous = this.Parameters[^1];
				if (!previous.Anonymous)
				{
					var previousValue = previous.Value.ToRaw();
					if (previousValue.Length == 0 || previousValue[^1] != '\n')
					{
						previous.Value.AddText("\n");
					}
				}
			}
		}

		retval = this.Factory.ParameterNodeFromParts(name, value);
		this.Parameters.Add(retval);
		return retval;
	}

	/// <summary>Adds a new anonymous parameter to the this. Copies the format of the last anonymous parameter, if there is one, then adds the parameter after it.</summary>
	/// <param name="value">The value of the parameter to add.</param>
	/// <returns>The added parameter.</returns>
	public ParameterNode Add(string value) => this.Add(value, ParameterFormat.Copy);

	/// <summary>Adds a new anonymous parameter to the this. Copies the format of the last anonymous parameter, if there is one, then adds the parameter after it.</summary>
	/// <param name="value">The value of the parameter to add.</param>
	/// <param name="paramFormat">The type of formatting to apply to the parameter value.</param>
	/// <returns>The added parameter.</returns>
	public ParameterNode Add(string value, ParameterFormat paramFormat) => this.Add(null, value, paramFormat);

	/// <summary>Adds a parameter with the specified value if it does not already exist.</summary>
	/// <param name="name">The name of the parameter to add.</param>
	/// <param name="value">The value of the parameter to add.</param>
	/// <param name="paramFormat">The type of formatting to apply to the parameter value.</param>
	/// <remarks>If the value already exists, even if blank, it will remain unchanged.</remarks>
	/// <returns>The parameter that was altered.</returns>
	public ParameterNode AddIfNotExists(string name, string value, ParameterFormat paramFormat) => this.Find(name) is ParameterNode parameter
		? parameter
		: this.Add(name, value, paramFormat);

	/// <summary>Finds a numbered parameter, whether it's anonymous or a numerically named parameter.</summary>
	/// <param name="number">The numbered parameter to search for.</param>
	/// <returns>The parameter, if found; otherwise, <see langword="null"/>.</returns>
	public ParameterNode? Find(int number)
	{
		var index = this.FindNumberedIndex(number);
		return index == -1 ? null : this.Parameters[index];
	}

	/// <summary>Finds the last parameter with any of the provided names.</summary>
	/// <param name="parameterNames">The names of the parameters to search for.</param>
	/// <returns>The requested parameter or <see langword="null"/> if not found.</returns>
	public ParameterNode? Find(params string[] parameterNames) => this.Find(false, parameterNames);

	/// <summary>Finds the last parameter with any of the provided names.</summary>
	/// <param name="ignoreCase">Whether to ignore case when checking parameter names.</param>
	/// <param name="parameterNames">The names of the parameters to search for.</param>
	/// <returns>The requested parameter or <see langword="null"/> if not found.</returns>
	public ParameterNode? Find(bool ignoreCase, params string[] parameterNames)
	{
		ParameterNode? retval = null;
		foreach (var parameter in this.FindAll(ignoreCase, parameterNames))
		{
			retval = parameter;
		}

		return retval;
	}

	/// <summary>Finds the last parameter with any of the provided names.</summary>
	/// <param name="parameterNames">The names of the parameters to search for.</param>
	/// <returns>The requested parameter or <see langword="null"/> if not found.</returns>
	public IEnumerable<ParameterNode> FindAll(params string[] parameterNames) => this.FindAll(false, parameterNames);

	/// <summary>Finds the last parameter with any of the provided names.</summary>
	/// <param name="parameterNames">The names of the parameters to search for.</param>
	/// <returns>The requested parameter or <see langword="null"/> if not found.</returns>
	public IEnumerable<ParameterNode> FindAll(IEnumerable<string> parameterNames) => this.FindAll(false, parameterNames);

	/// <summary>Finds the last parameter with any of the provided names.</summary>
	/// <param name="ignoreCase">Whether to ignore case when checking parameter names.</param>
	/// <param name="parameterNames">The names of the parameters to search for.</param>
	/// <returns>The requested parameter or <see langword="null"/> if not found.</returns>
	public IEnumerable<ParameterNode> FindAll(bool ignoreCase, params string[] parameterNames) => this.FindAll(ignoreCase, (IEnumerable<string>)parameterNames);

	/// <summary>Finds the last parameter with any of the provided names.</summary>
	/// <param name="ignoreCase">Whether to ignore case when checking parameter names.</param>
	/// <param name="parameterNames">The names of the parameters to search for.</param>
	/// <returns>The requested parameter or <see langword="null"/> if not found.</returns>
	public IEnumerable<ParameterNode> FindAll(bool ignoreCase, IEnumerable<string> parameterNames)
	{
		ArgumentNullException.ThrowIfNull(parameterNames);
		return FindAllInternal(ignoreCase, parameterNames);

		IEnumerable<ParameterNode> FindAllInternal(bool ignoreCase, IEnumerable<string> parameterNames)
		{
			HashSet<string> nameSet = new(parameterNames, ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
			foreach (var (name, parameter) in this.GetResolvedParameters())
			{
				if (nameSet.Contains(name))
				{
					yield return parameter;
				}
			}
		}
	}

	/// <summary>Finds the index of the named or numbered parameter.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The index of the requested parameter or -1 if not found.</returns>
	public int FindIndex(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		var retval = -1;
		var anonIndex = 0;
		for (var i = 0; i < this.Parameters.Count; i++)
		{
			var paramName = this.Parameters[i].Name?.ToValue() ?? (++anonIndex).ToStringInvariant();
			if (paramName.OrdinalEquals(name))
			{
				retval = i;
			}
		}

		return retval;
	}

	/// <summary>Finds a numbered parameter, whether it's anonymous or a numerically named parameter.</summary>
	/// <param name="number">The numbered parameter to search for.</param>
	/// <returns>The parameter, if found; otherwise, <see langword="null"/>.</returns>
	public int FindNumberedIndex(int number)
	{
		var retval = -1;
		var i = 0;
		var name = number.ToStringInvariant();
		for (var index = 0; index < this.Parameters.Count; index++)
		{
			var node = this.Parameters[index];
			if (node.Name == null)
			{
				if (++i == number)
				{
					retval = index;
				}
			}
			else if (node.Name.ToValue().OrdinalEquals(name))
			{
				retval = index;
			}
		}

		return retval;
	}

	/// <summary>Gets a simple collection of all numbered parameters.</summary>
	/// <value>The numbered parameters.</value>
	/// <remarks>Parameters returned by this function include both fully anonymous and numerically named parameters. The index returned is not guaranteed to be unique or consecutive. For example, a template like <c>{{Test|anon1a|anon2|1=anon1b|anon3}}</c> would return, in order: 1=anon1a, 2=anon2, 1=anon1b, 3=anon3.</remarks>
	/// <returns>A tuple containing the parameter number as well as the parameter itself.</returns>
	public IEnumerable<(int Index, ParameterNode Parameter)> GetNumericParameters()
	{
		return GetNumericParametersInternal();

		IEnumerable<(int Index, ParameterNode Parameter)> GetNumericParametersInternal()
		{
			var i = 0;
			foreach (var parameter in this.Parameters)
			{
				if (parameter.Anonymous)
				{
					yield return (++i, parameter);
				}
				else if (parameter.GetNumberFromName() is var namedNumber && namedNumber > 0)
				{
					yield return (namedNumber, parameter);
				}
			}
		}
	}

	/// <summary>Gets numeric parameters in order, resolving conflicts in the same manner as MediaWiki does.</summary>
	/// <returns>A read-only dictionary of the parameters.</returns>
	public IReadOnlyDictionary<int, ParameterNode> GetNumericParametersSorted() => this.GetNumericParametersSorted(false);

	/// <summary>Gets numeric parameters in order, resolving conflicts in the same manner as MediaWiki does.</summary>
	/// <param name="addMissing">Set to <see langword="true"/> if missing parameters (e.g., <c>{{Template|1=First|3=Missing2}}</c>) should be inserted as <see langword="null"/> values.</param>
	/// <returns>A read-only dictionary of the parameters.</returns>
	public SortedDictionary<int, ParameterNode> GetNumericParametersSorted(bool addMissing)
	{
		SortedDictionary<int, ParameterNode> retval = [];
		var highest = 0;
		foreach (var (index, parameter) in this.GetNumericParameters())
		{
			if (index > highest)
			{
				highest = index;
			}

			retval[index] = parameter;
		}

		if (addMissing)
		{
			for (var i = 1; i < highest; i++)
			{
				if (!retval.ContainsKey(i))
				{
					retval.Add(i, this.Factory.ParameterNodeFromParts(string.Empty));
				}
			}
		}

		return retval;
	}

	/// <summary>Get the trimmed raw value of a parameter or <see langword="null"/> if not found.</summary>
	/// <param name="number">The numbered parameter to search for.</param>
	/// <param name="raw">Whether to get the full raw text or the half-parsed text.</param>
	/// <returns>The trimmed raw text of the parameter value or <see langword="null"/> if not found.</returns>
	public string? GetValueText(int number, bool raw) => this.Find(number)?.GetValueText(raw);

	/// <summary>Get the trimmed raw value of a parameter or <see langword="null"/> if not found.</summary>
	/// <param name="name">The name of the parameter to search for.</param>
	/// <param name="raw">Whether to get the full raw text or the half-parsed text.</param>
	/// <returns>The trimmed raw text of the parameter value or <see langword="null"/> if not found.</returns>
	public string? GetValueText(string name, bool raw) => this.Find(name)?.GetValueText(raw);

	/// <summary>Gets the parameters with the indexed named for anonymous parameters.</summary>
	/// <returns>A tuple containing the parameter name as well as the parameter itself.</returns>
	public IEnumerable<(string Name, ParameterNode Parameter)> GetResolvedParameters()
	{
		return GetResolvedParametersInternal();

		IEnumerable<(string Name, ParameterNode Parameter)> GetResolvedParametersInternal()
		{
			var anonIndex = 0;
			foreach (var parameter in this.Parameters)
			{
				var name = parameter.Name?.ToValue().Trim() ?? (++anonIndex).ToStringInvariant();
				yield return (name, parameter);
			}
		}
	}

	/// <summary>Parses the title and returns the trimmed value.</summary>
	/// <param name="raw">Whether or not to return the raw text.</param>
	/// <remarks>In raw mode, the text will be trimmed and nothing more. In value mode, the text will be <see cref="WikiTextUtilities.DecodeAndNormalize(string)">decoded and normalized</see> before trimming.</remarks>
	/// <returns>The title.</returns>
	public string GetTitleText(bool raw = false)
	{
		if (raw)
		{
			return this.TitleNodes.ToRaw().Trim();
		}

		var retval = this.TitleNodes.ToValue();
		retval = WikiTextUtilities.DecodeAndNormalize(retval);
		return retval.Trim();
	}

	/// <summary>Get the trimmed value of a parameter or <see langword="null"/> if not found.</summary>
	/// <param name="number">The numbered parameter to search for.</param>
	/// <returns>The trimmed text of the parameter value or <see langword="null"/> if not found.</returns>
	public string? GetValue(int number) => this.Find(number)?.GetValueText(false);

	/// <summary>Get the trimmed value of a parameter or null.</summary>
	/// <param name="name">The name of the parameter to search for.</param>
	/// <returns>The trimmed text of the parameter value or <see langword="null"/> if not found.</returns>
	public string? GetValue(string name) => this.Find(name)?.GetValueText(false);

	/// <summary>Checks whether there are any anonymous parameters.</summary>
	/// <returns><see langword="true"/> if the template contains at least one anonymous parameter; otherwise, <see langword="false"/>.</returns>
	public bool HasAnonymous()
	{
		foreach (var param in this.Parameters)
		{
			if (param.Anonymous)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Checks whether any parameters have numeric names.</summary>
	/// <returns><see langword="true"/> if the parameter collection has any names which are valid integers; otherwise, <see langword="false"/>.</returns>
	public bool HasNumericNames()
	{
		foreach (var param in this.Parameters)
		{
			if (!param.Anonymous && int.TryParse(param.Name?.ToValue(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Gets template parameters grouped into clusters based on their index.</summary>
	/// <param name="length">The length of each cluster.</param>
	/// <returns>Numeric and numerically-numbered parameters in groups of <paramref name="length"/>.</returns>
	/// <example>Using <c>ParameterCluster(2)</c> on <c>{{MyTemplate|A|1|B|2|C|2=0}}</c> would return three lists: { "A", "0" }, { "B", "2" }, and { "C", null }. In the first case, "0" is returned because of the overridden parameter <c>2=0</c>. In the last case, <see langword="null"/> is returned because the parameter has no pairing within the template call. </example>
	public IEnumerable<IList<ParameterNode>> ParameterCluster(int length)
	{
		return ParameterClusterInternal(length);

		IEnumerable<IList<ParameterNode>> ParameterClusterInternal(int length)
		{
			var parameters = this.GetNumericParametersSorted(true);
			var i = 1;
			List<ParameterNode> retval = [];
			while (i < parameters.Count)
			{
				for (var j = 0; j < length; j++)
				{
					retval.Add(parameters[i + j]);
				}

				yield return retval;
				retval = [];
				i += length;
			}

			if (retval.Count > 0)
			{
				while (retval.Count < length)
				{
					retval.Add(this.Factory.ParameterNodeFromParts(string.Empty));
				}

				yield return retval;
			}
		}
	}

	/// <summary>Converts a collection of <see cref="ParameterNode"/>s to key and value strings.</summary>
	/// <returns>An enumeration of key/value strings. The key string is nullable.</returns>
	public IEnumerable<(string? Key, string Value)> ParametersToKeysAndValues()
	{
		return ParametersToKeysAndValuesInternal();

		IEnumerable<(string? Key, string Value)> ParametersToKeysAndValuesInternal()
		{
			foreach (var param in this.Parameters)
			{
				var value = param.Value.ToRaw();
				yield return param.Name is WikiNodeCollection name
					? (name.ToRaw().Trim(), value.Trim())
					: (null, value);
			}
		}
	}

	/// <summary>Gets the highest-priority match based on the order of <paramref name="parameterNames"/> and returns that value or <see langword="null"/>.</summary>
	/// <param name="parameterNames">The case-sensitive names of the parameters to search for.</param>
	/// <returns>The requested parameter or <see langword="null"/> if not found.</returns>
	public ParameterNode? PrioritizedFind(params string[] parameterNames) => this.PrioritizedFind(false, parameterNames);

	/// <summary>Gets the highest-priority match based on the order of <paramref name="parameterNames"/> and returns that value or <see langword="null"/>.</summary>
	/// <param name="ignoreCase">Whether to ignore case when checking parameter names.</param>
	/// <param name="parameterNames">The names of the parameters to search for.</param>
	/// <returns>The requested parameter or <see langword="null"/> if not found.</returns>
	public ParameterNode? PrioritizedFind(bool ignoreCase, params string[] parameterNames)
	{
		ArgumentNullException.ThrowIfNull(parameterNames);

		var comparison = ignoreCase
			? StringComparison.OrdinalIgnoreCase
			: StringComparison.Ordinal;
		var paramList = new List<(string Name, ParameterNode Value)>(this.GetResolvedParameters());
		foreach (var param in parameterNames)
		{
			for (var i = paramList.Count - 1; i >= 0; i--)
			{
				if (paramList[i].Name.Equals(param, comparison))
				{
					return paramList[i].Value;
				}
			}
		}

		return null;
	}

	/// <summary>Finds the parameters with the given name and removes it.</summary>
	/// <param name="parameterName">The name of the parameter.</param>
	/// <returns><see langword="true"/>if any parameters were removed.</returns>
	/// <remarks>In the event of a duplicate parameter, all parameters with the same name will be removed.</remarks>
	public bool Remove(string parameterName)
	{
		ArgumentNullException.ThrowIfNull(parameterName);
		var retval = false;
		var anonIndex = 0;
		var i = 0;
		while (i < this.Parameters.Count)
		{
			var name = this.Parameters[i].Name?.ToValue();
			if (string.IsNullOrEmpty(name))
			{
				++anonIndex;
				name = anonIndex.ToStringInvariant();
			}

			if (name.OrdinalEquals(parameterName))
			{
				if (i == this.Parameters.Count - 1)
				{
					var lastParam = this.Parameters[^1];
					var embedded = EmbeddedValue.FindWhitespace(lastParam.Value.ToValue());
					if (this.Parameters.Count > 1)
					{
						var newLast = this.Parameters[^2];
						newLast.Value.Trim();
						if (embedded.After.Length > 0)
						{
							newLast.Value.AddText(embedded.After);
						}
					}
				}

				this.Parameters.RemoveAt(i);
				retval = true;
			}
			else
			{
				i++;
			}
		}

		return retval;
	}

	/// <summary>Removes any parameters with the same name as a later parameter.</summary>
	/// <remarks>Anonymous parameters that are replaced with numbered parameters will be blanked but not removed. This is to prevent the issues associated with constructs like <c>{{Template|abc|def|ghi|2=def=xyz}}</c> and other edge cases that will likely require human intervention.</remarks>
	public void RemoveDuplicates()
	{
		Dictionary<string, int> nameList = new(StringComparer.Ordinal);
		var removals = new List<int>();
		var anonIndex = 0;
		for (var index = 0; index < this.Parameters.Count; index++)
		{
			var name = this.Parameters[index].Name?.ToValue() ?? (++anonIndex).ToStringInvariant();
			if (nameList.TryGetValue(name, out var offset))
			{
				// MediaWiki uses is_int() to process what's an integer, and this does not seem to allow for variant numeral systems like Hebrew, only Arabic digits, so InvariantCulture is used here.
				if (int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
				{
					this.Parameters[offset].Value.Clear();
				}
				else
				{
					removals.Add(offset);
				}
			}

			nameList[name] = index;
		}

		for (var i = removals.Count - 1; i >= 0; i--)
		{
			this.Parameters.RemoveAt(removals[i]);
		}
	}

	/// <summary>Removes any named parameters that only have whitespace values.</summary>
	/// <remarks>Anonymous parameters are not removed, even if empty, since that would alter the numbering of all subsequent anonymous parameters. In the case of duplicate parameters, empties will be removed regardless of where they show up in sequence, meaning that values could be altered. To avoid that issue, run <see cref="RemoveDuplicates()"/> first.</remarks>
	public void RemoveEmpties()
	{
		for (var index = this.Parameters.Count - 1; index >= 0; index--)
		{
			var param = this.Parameters[index];
			if (!param.Anonymous && param.GetValueText(false).Length == 0)
			{
				this.Parameters.RemoveAt(index);
			}
		}
	}

	/// <summary>Removes any named parameters that only have whitespace values, excluding the parameter names specified.</summary>
	/// <param name="exclusions">Parameter names not to remove, even if empty. To support case-insensitive parameters, pass an <see cref="IReadOnlySet{T}"/> with the appropriate comparer; otherwise, Ordinal comparison will be used.</param>
	/// <remarks>Anonymous parameters are not removed, even if empty, since that would alter the numbering of all subsequent anonymous parameters. In the case of duplicate parameters, empties will be removed regardless of where they show up in sequence, meaning that values could be altered. To avoid that issue, run <see cref="RemoveDuplicates()"/> first.</remarks>
	public void RemoveEmpties(IEnumerable<string> exclusions)
	{
		var set = exclusions is IReadOnlySet<string> alreadySet
			? alreadySet
			: new HashSet<string>(exclusions, StringComparer.Ordinal);
		if (set.Count == 0)
		{
			this.RemoveEmpties();
			return;
		}

		for (var index = this.Parameters.Count - 1; index >= 0; index--)
		{
			var param = this.Parameters[index];
			if (!param.Anonymous && param.GetValueText(false).Length == 0 && !set.Contains(param.GetNameText()!))
			{
				this.Parameters.RemoveAt(index);
			}
		}
	}

	/// <summary>Finds the parameters with the given name and removes it.</summary>
	/// <param name="parameterName">The name of the parameter.</param>
	/// <param name="condition">The condition for the parameter to be removed.</param>
	/// <returns><see langword="true"/>if any parameters were removed.</returns>
	/// <remarks>In the event of a duplicate parameter, all parameters with the same name will be removed.</remarks>
	public bool RemoveIfValue(string parameterName, Predicate<WikiNodeCollection?> condition)
	{
		ArgumentNullException.ThrowIfNull(parameterName);
		ArgumentNullException.ThrowIfNull(condition);
		return condition(this.Find(parameterName)?.Value) && this.Remove(parameterName);
	}

	/// <summary>Finds the parameters with the given name and removes it.</summary>
	/// <param name="parameterName">The name of the parameter.</param>
	/// <param name="condition">The condition for the parameter to be removed.</param>
	/// <returns><see langword="true"/>if any parameters were removed.</returns>
	/// <remarks>In the event of a duplicate parameter, all parameters with the same name will be removed.</remarks>
	public bool RemoveIf(string parameterName, bool condition) => condition && this.Remove(parameterName);

	/// <summary>Finds the parameters with the given name and removes it.</summary>
	/// <param name="from">The current name of the parameter to rename.</param>
	/// <param name="to">What to rename the parameter to.</param>
	/// <returns><see langword="true"/>if any parameters were removed.</returns>
	/// <remarks>In the event of a duplicate parameter, all parameters with the same name will be removed.</remarks>
	public bool RenameParameter(string from, string to)
	{
		var retval = false;
		foreach (var parameter in this.FindAll(from))
		{
			parameter.Name?.Clear();
			parameter.SetName(to);
			retval = true;
		}

		return retval;
	}

	/// <summary>Sets a new Title value. preserving whitespace.</summary>
	/// <param name="newTitle">The new title.</param>
	public void SetTitle(string newTitle) => this.SetTitle(newTitle, ParameterFormat.Copy);

	/// <summary>Sets a new Title value. preserving whitespace.</summary>
	/// <param name="newTitle">The new title.</param>
	/// <param name="format">The format for the title, treating it as though it were an anonymous parameter.</param>
	public void SetTitle(string newTitle, ParameterFormat format)
	{
		newTitle ??= string.Empty;
		var formattedTitle = format switch
		{
			ParameterFormat.Copy when EmbeddedValue.FindWhitespace(this.TitleNodes.ToValue()) is var embedded
				=> embedded.Before + newTitle + embedded.After,
			ParameterFormat.PackedTrail when EmbeddedValue.FindWhitespace(this.TitleNodes.ToValue()) is var embedded
				=> embedded.Before + newTitle.TrimEnd(),
			ParameterFormat.Packed
				=> newTitle.Trim(),
			ParameterFormat.OnePerLine
				=> newTitle.Trim() + '\n',
			ParameterFormat.Verbatim or _
				=> newTitle,
		};

		this.TitleNodes.Clear();
		this.TitleNodes.AddText(formattedTitle);
	}

	/// <summary>Sorts parameters in the order specified.</summary>
	/// <param name="sortOrder">A list of parameter names in the order to sort them.</param>
	/// <remarks>Any parameters not specified in <paramref name="sortOrder"/> will be moved after the specified parameters, and will otherwise retain their original order.</remarks>
	public void Sort(params string[] sortOrder) => this.Sort(sortOrder as IEnumerable<string>);

	/// <summary>Sorts parameters in the order specified.</summary>
	/// <param name="sortOrder">A list of parameter names in the order to sort them.</param>
	/// <remarks>Any parameters not specified in <paramref name="sortOrder"/> will be moved after the specified parameters, and will otherwise retain their original order.</remarks>
	public void Sort(IEnumerable<string> sortOrder)
	{
		ArgumentNullException.ThrowIfNull(sortOrder);
		Dictionary<string, int> indeces = new(StringComparer.Ordinal);
		var i = 0;
		foreach (var value in sortOrder)
		{
			indeces.Add(value, i);
			i++;
		}

		var sorted = new ParameterNode?[indeces.Count];
		List<ParameterNode> unsorted = [];
		foreach (var (name, parameter) in this.GetResolvedParameters())
		{
			var index = indeces.GetValueOrDefault(name, -1);
			if (index == -1)
			{
				unsorted.Add(parameter);
			}
			else
			{
				sorted[index] = parameter;
			}
		}

		this.Parameters.Clear();
		foreach (var parameter in sorted)
		{
			if (parameter != null)
			{
				this.Parameters.Add(parameter);
			}
		}

		foreach (var parameter in unsorted)
		{
			this.Parameters.Add(parameter);
		}
	}

	/// <summary>Returns the value of a template parameter or the default value.</summary>
	/// <param name="parameterName">The parameter name.</param>
	/// <returns><see langword="true"/> if the parameter is null or consists entirely of whitespace; otherwise, <see langword="false"/>.</returns>
	public bool TrueOrFalse(string parameterName) => this.GetValueText(parameterName, true)?.Length != 0;

	/// <summary>Changes the value of a parameter to the specified value, or adds the parameter if it doesn't exist.</summary>
	/// <param name="name">The name of the parameter to add.</param>
	/// <param name="value">The value of the parameter to add.</param>
	/// <returns>The parameter that was altered.</returns>
	public ParameterNode? Update(string name, string? value) => this.Update(name, value, ParameterFormat.Copy, false);

	/// <summary>Updates a parameter only if it's not loosely equal to the existing value, based on the comparer provided.</summary>
	/// <param name="name">The name of the parameter to update or remove.</param>
	/// <param name="value">The value to update to.</param>
	/// <param name="paramFormat">The type of formatting to apply to the parameter value.</param>
	/// <param name="comparer">The string comparer to define loose equality.</param>
	/// <returns>The parameter affected, regardless of whether it was changed.</returns>
	/// <remarks>This method can be used for things like case-insensitive checks or removing markup before determining whether the value should be updated.</remarks>
	public ParameterNode? Update(string name, string value, ParameterFormat paramFormat, IEqualityComparer<string> comparer)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(value);
		if (this.Find(name) is ParameterNode parameter)
		{
			parameter.Update(value, paramFormat, comparer);
			return parameter;
		}

		return this.Add(name, value, paramFormat);
	}

	/// <summary>Changes the value of a parameter to the specified value, or adds the parameter if it doesn't exist. Also applies the selected formatting.</summary>
	/// <param name="name">The name of the parameter to add.</param>
	/// <param name="value">The value of the parameter to add.</param>
	/// <param name="paramFormat">The type of formatting to apply to the parameter value if being added. For existing parameters, the existing format will be retained.</param>
	/// <param name="removeIfEmpty">If set to <see langword="true"/> and <paramref name="value"/> is an empty string, remove the parameter. Otherwise, the parameter will only be removed if <paramref name="value"/> is <see langword="null"/>.</param>
	/// <returns>The added parameter.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the parameter is not found.</exception>
	public ParameterNode? Update(string name, string? value, ParameterFormat paramFormat, bool removeIfEmpty) => this.UpdateOrRemove(name, value, paramFormat, value is null || (removeIfEmpty && value.Length == 0));

	/// <summary>Updates a parameter value if the current value is entirely whitespace or the parameter is missing.</summary>
	/// <param name="name">The name of the parameter to update.</param>
	/// <param name="value">The value to update the parameter to.</param>
	/// <returns>The parameter affected, regardless of whether it was changed.</returns>
	public ParameterNode UpdateIfEmpty(string name, string value) => this.UpdateIfEmpty(name, value, ParameterFormat.Copy);

	/// <summary>Updates a parameter with the specified value if it is blank or does not exist.</summary>
	/// <param name="name">The name of the parameter to update.</param>
	/// <param name="value">The value to update the parameter to.</param>
	/// <param name="paramFormat">The type of formatting to apply to the parameter value.</param>
	/// <returns>The parameter affected, regardless of whether it was changed.</returns>
	public ParameterNode UpdateIfEmpty(string name, string value, ParameterFormat paramFormat)
	{
		if (this.Find(name) is ParameterNode parameter)
		{
			if (parameter.GetValueText(false).Length == 0)
			{
				parameter.SetValue(value, paramFormat);
			}

			return parameter;
		}

		return this.Add(name, value, paramFormat);
	}

	/// <summary>Updates a parameter, or removes it if <paramref name="removeCondition"/> is <see langword="true"/>.</summary>
	/// <param name="name">The name of the parameter to update or remove.</param>
	/// <param name="value">The value to update to.</param>
	/// <param name="paramFormat">The type of formatting to apply to the parameter value.</param>
	/// <param name="removeCondition">Whether the parameter should be removed.</param>
	/// <returns>The parameter affected, regardless of whether it was changed.</returns>
	public ParameterNode? UpdateOrRemove(string name, string? value, ParameterFormat paramFormat, bool removeCondition)
	{
		ArgumentNullException.ThrowIfNull(name);
		if (removeCondition)
		{
			this.Remove(name);
			return null;
		}

		// "value is null" is a valid removeCondition, so we only throw after the remove condition has been checked.
		ArgumentNullException.ThrowIfNull(value);
		if (this.Find(name) is ParameterNode retval)
		{
			retval.SetValue(value, paramFormat);
			return retval;
		}

		var index = paramFormat == ParameterFormat.Copy
			? this.FindCopyParameter(false)
			: -1;
		if (index == -1)
		{
			value = ParameterNode.TrimValue(value, paramFormat);
			retval = this.Factory.ParameterNodeFromParts(name, value);
			this.Parameters.Add(retval);
			return retval;
		}

		var previous = this.Parameters[index];
		retval = this.Factory.ParameterNodeFromOther(previous, name, value);
		this.Parameters.Insert(index + 1, retval);
		return retval;
	}
	#endregion

	#region Public Override Methods

	/// <summary>Returns a <see cref="string"/> that represents this instance.</summary>
	/// <returns>A <see cref="string"/> that represents this instance.</returns>
	public override string ToString() => this.Parameters.Count == 0 ? "{{Template}}" : $"{{Template|Count = {this.Parameters.Count}}}";
	#endregion

	#region Private Methods
	private int FindCopyParameter(bool isAnon)
	{
		for (var i = this.Parameters.Count - 1; i >= 0; i--)
		{
			if (this.Parameters[i].Anonymous == isAnon)
			{
				return i;
			}
		}

		return -1;
	}
	#endregion
}