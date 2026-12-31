#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member (no intention to document this file)
namespace RobinHood70.WallE.Eve.Modules;

using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RobinHood70.WallE.Design;
using RobinHood70.WallE.Properties;
using RobinHood70.WikiCommon.RequestBuilder;

public abstract class ActionModule<TInput, TOutput>(WikiAbstractionLayer wal) : ActionModule(wal)
	where TInput : class
	where TOutput : class
{
	#region Protected Virtual Properties
	protected virtual bool ForceCustomDeserialization => false;
	#endregion

	#region Public Methods
	public virtual TOutput Submit(TInput input)
	{
		this.BeforeSubmit();
		var request = this.CreateRequest(input);
		var response = this.Wal.SendRequest(request);
		return this.ParseResponse(response);
	}
	#endregion

	#region Protected Abstract Methods
	protected abstract void BuildRequestLocal(Request request, TInput input);

	protected abstract TOutput DeserializeResult(JToken result);
	#endregion

	#region Protected Virtual Methods
	protected virtual TOutput DeserializeCustom(string result)
	{
		ArgumentNullException.ThrowIfNull(result);
		if (result.Contains("$wgEnableAPI", StringComparison.Ordinal))
		{
			throw WikiException.General(WikiAbstractionLayer.ApiDisabledCode, EveMessages.ApiDisabled);
		}

		throw new WikiException(EveMessages.ResultInvalid);
	}

	// This version is for responses like OpenSearch where the Json should be valid, but is an array rather than an object.
	protected virtual TOutput DeserializeCustom(JToken result) => throw new WikiException(EveMessages.ResultInvalid);
	#endregion

	#region Private Methods
	private Request CreateRequest(TInput input)
	{
		ArgumentNullException.ThrowIfNull(input);
		var request = this.CreateBaseRequest();
		request.Prefix = this.Prefix;
		this.BuildRequestLocal(request, input);
		request.Prefix = string.Empty;

		return request;
	}

	private TOutput ParseResponse(string response)
	{
		if (this.ForceCustomDeserialization)
		{
			return this.DeserializeCustom(response);
		}

		try
		{
			var result = ToJson(response);
			if (result.Type != JTokenType.Object)
			{
				// Because this is customized, none of the standard checks are applied. A null result could well be valid here.
				return this.DeserializeCustom(result);
			}

			this.DeserializeAction(result);

			// result[this.Name] should only ever be null for methods that pay no attention to the result, like Logout, so rather than worry about nullability issues, we call DeserializeCustom with an empty string.
			var moduleResult = result[this.Name];
			return moduleResult is null
				? this.DeserializeCustom(string.Empty)
				: this.DeserializeResult(moduleResult) ?? throw WikiException.General("null-result", $"{this.Name} was found in the results, but the deserializer returned null.");
		}
		catch (JsonReaderException)
		{
			// Invalid JSON, try DeserializeCustom in case response could be either/or, or programmer forgot to mark it as forced custom deserialization.
			return this.DeserializeCustom(response);
		}
	}
	#endregion
}