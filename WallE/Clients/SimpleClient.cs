namespace RobinHood70.WallE.Clients;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using RobinHood70.CommonCode;

/// <summary>Provides a simple client to work with WallE.</summary>
public partial class SimpleClient : IMediaWikiClient, IDisposable
{
	#region Constants
	private static readonly HashAlgorithmName CookieHashType = HashAlgorithmName.MD5;
	#endregion

	#region Static Fields
	private static readonly JsonSerializerSettings SerializerSettings = new()
	{
		ContractResolver = new DefaultContractResolver
		{
			IgnoreSerializableAttribute = false
		}
	};
	#endregion

	#region Fields
	private readonly CancellationToken cancellationToken;
	private readonly CookieContainer cookieContainer = new();
	private readonly string? cookiesLocation;
	private readonly ILogger logger;
	private readonly SimpleClientRetryHandler retryHandler;
	private readonly HttpClient httpClient;
	private readonly HttpClientHandler webHandler;
	private bool disposed;
	private string? previousHash;
	#endregion

	#region Constructors

	/// <summary>Initializes a new instance of the <see cref="SimpleClient"/> class.</summary>
	/// <param name="cancellationToken">A standard cancellation token that cancels any long operation.</param>
	public SimpleClient(CancellationToken cancellationToken)
		: this(null, null, null, null, cancellationToken)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SimpleClient"/> class.</summary>
	/// <param name="cookiesLocation">The full file name of the file cookies should be stored in.</param>
	/// <param name="cancellationToken">A standard cancellation token that cancels any long operation.</param>
	public SimpleClient(string cookiesLocation, CancellationToken cancellationToken)
		: this(cookiesLocation, null, null, null, cancellationToken: cancellationToken)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SimpleClient"/> class.</summary>
	/// <param name="contactInfo">Contact info to be sent in user agent.</param>
	/// <param name="cookiesLocation">The full file name of the file cookies should be stored in. If <see langword="null"/>, cookies will not be persisted between sessions.</param>
	/// <param name="credentials">Authentication for <see cref="HttpClientHandler"/> if site requires a password in order to reach the wiki.</param>
	/// <param name="logger">The logger to use for warnings and error messages.</param>
	/// <param name="cancellationToken">A standard cancellation token that cancels any long operation.</param>
	public SimpleClient(string? contactInfo, string? cookiesLocation, ICredentials? credentials, ILogger? logger, CancellationToken cancellationToken)
	{
		this.UserAgent = ClientShared.BuildUserAgent(contactInfo);
		this.cookiesLocation = cookiesLocation;
		this.cancellationToken = cancellationToken;
		this.logger = logger ?? NullLogger.Instance;

		this.LoadCookies();

		this.webHandler = new()
		{
			AllowAutoRedirect = true,
			AutomaticDecompression = DecompressionMethods.All,
			CookieContainer = this.cookieContainer,
			Credentials = credentials,
			UseCookies = true,
		};

		this.retryHandler = new SimpleClientRetryHandler(this, this.webHandler);
		HttpClient client = new(this.retryHandler)
		{
			Timeout = TimeSpan.FromSeconds(300) // TODO: Manually added timeout for now. Excessive to allow large downloads like ESO icons file. Better to see if we can chunk the download or something.
		};

		var headers = client.DefaultRequestHeaders;
		headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
		headers.ExpectContinue = false;
		headers.UserAgent.ParseAdd(this.UserAgent);
		this.httpClient = client;
	}
	#endregion

	#region Events

	/// <inheritdoc/>
	public event StrongEventHandler<IMediaWikiClient, DelayEventArgs>? DelayComplete;

	/// <inheritdoc/>
	public event StrongEventHandler<IMediaWikiClient, DelayEventArgs>? RequestingDelay;
	#endregion

	#region Public Properties

	/// <summary>Gets or sets the number of times a request will be retried if it fails.</summary>
	public int Retries { get; set; } = 3;

	/// <summary>Gets or sets the amount of time between retries if a request fails.</summary>
	public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(10);

	/// <inheritdoc/>
	public string UserAgent { get; }
	#endregion

	#region Public Methods

	/// <summary>Clears all cookies for a specific URI or for all URIs.</summary>
	/// <param name="uri">The URI whose cookies should be cleared. If <see langword="null"/>, cookies for all URIs will be cleared.</param>
	public void ClearCookies(Uri? uri)
	{
		var cookies = uri is null
			? this.cookieContainer.GetAllCookies()
			: this.cookieContainer.GetCookies(uri);
		foreach (var cookie in cookies as IEnumerable<Cookie>)
		{
			cookie.Expires = DateTime.Now.Subtract(TimeSpan.FromDays(1));
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <inheritdoc/>
	public bool DownloadFile(Uri uri, string? fileName)
	{
		var progress = new Progress<double>();
		return this.DownloadFileAsync(uri, fileName, progress).Result;
	}

	/// <inheritdoc/>
	public void ExpireAll()
	{
#if NET6_0_OR_GREATER
		foreach (var cookie in (IEnumerable<Cookie>)this.cookieContainer.GetAllCookies())
		{
			cookie.Expired = true;
		}
#endif
	}

	/// <inheritdoc/>
	public string Get(Uri uri)
	{
		using HttpRequestMessage request = new(HttpMethod.Get, uri);
		using var response = this.httpClient.Send(request, this.cancellationToken);
		this.SaveCookies();
		return GetResponseText(response);
	}

	/// <inheritdoc/>
	public string Post(Uri uri, HttpContent content)
	{
		using HttpRequestMessage request = new(HttpMethod.Post, uri);
		request.Content = content;
		using var response = this.httpClient.Send(request, this.cancellationToken);
		this.SaveCookies();
		return GetResponseText(response);
	}

	/// <inheritdoc/>
	public bool RequestDelay(TimeSpan delayTime, DelayReason reason, string description)
	{
		if (delayTime <= TimeSpan.Zero)
		{
			return true;
		}

		DelayEventArgs e = new(delayTime, reason, description);
		this.OnRequestingDelay(e);
		if (e.Cancel)
		{
			return false;
		}

		Task.Delay(delayTime, this.cancellationToken).Wait(this.cancellationToken);
		this.OnDelayComplete(e);

		return true;
	}

	/// <inheritdoc/>
	public bool UriExists(Uri uri)
	{
		using HttpRequestMessage request = new(HttpMethod.Head, uri);
		using var response = this.httpClient.Send(request, this.cancellationToken);
		this.SaveCookies();
		return response.IsSuccessStatusCode;
	}
	#endregion

	#region Protected Virtual Methods

	/// <summary>Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.</summary>
	/// <param name="disposing"><see langword="true"/> if the object is being disposed; <see langword="false"/> if it's finalizing.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (disposing && !this.disposed)
		{
			this.webHandler.Dispose();
			this.retryHandler.Dispose();
			this.httpClient.Dispose();
		}

		this.disposed = true;
	}

	/// <summary>The action to be taken when after a requested delay has been completed.</summary>
	/// <param name="e">The sending <see cref="DelayEventArgs"/>.</param>
	/// <seealso cref="OnRequestingDelay(DelayEventArgs)"/>
	protected virtual void OnDelayComplete(DelayEventArgs e) => this.DelayComplete?.Invoke(this, e);

	/// <summary>The action to be taken when a delay is requested. Delays can be the result of a Retry-After header, an error, or an external process that needs to throttle communications.</summary>
	/// <param name="e">The sending <see cref="DelayEventArgs"/>.</param>
	/// <seealso cref="OnDelayComplete(DelayEventArgs)"/>
	protected virtual void OnRequestingDelay(DelayEventArgs e) => this.RequestingDelay?.Invoke(this, e);
	#endregion

	#region Private Static Methods
	private static string GetResponseText(HttpResponseMessage response)
	{
		using var respStream = response.Content.ReadAsStream();
		using StreamReader reader = new(respStream);
		return reader.ReadToEnd();
	}

	[LoggerMessage(LogLevel.Warning, "Could not load cookie: {cookie}")]
	private static partial void LoadCookieFailed(ILogger logger, Cookie cookie, CookieException ce);

	[LoggerMessage(LogLevel.Warning, "Could not delete file: {fileName}")]
	private static partial void FileDeleteFailed(ILogger logger, string fileName, Exception ex);
	#endregion

	#region Private Methods

	private async Task<bool> DownloadFileAsync(Uri uri, string? fileName, IProgress<double>? progress = null)
	{
		// Primarily written by Google AI with minor modifications.
		const int bufferSize = 81920;
		const int maxRetries = 5;

		ArgumentNullException.ThrowIfNull(uri);

		long totalBytesDownloaded = 0;
		long? totalFileSize = null;
		var lastReportedPercent = -1;
		var attempt = 0;

		// Ensure any stale file from an earlier run is cleared before starting
		this.TryDelete(fileName);

		var buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
		try
		{
			while (true)
			{
				this.cancellationToken.ThrowIfCancellationRequested();

				try
				{
					using HttpRequestMessage request = new(HttpMethod.Get, uri);

					// Resume from where we left off if a previous attempt failed partway
					if (totalBytesDownloaded > 0)
					{
						request.Headers.Range = new RangeHeaderValue(totalBytesDownloaded, null);
					}

					using var response = await this.httpClient.SendAsync(
						request,
						HttpCompletionOption.ResponseHeadersRead,
						this.cancellationToken).ConfigureAwait(false);

					// If the server ignored the Range header and returned 200 OK instead of 206 Partial Content,
					// restart from byte 0 so we don't append duplicate data.
					if (totalBytesDownloaded > 0 && response.StatusCode == HttpStatusCode.OK)
					{
						totalBytesDownloaded = 0;
						this.TryDelete(fileName);
					}

					response.EnsureSuccessStatusCode();

					totalFileSize ??= response.Content.Headers.ContentRange?.Length
									  ?? response.Content.Headers.ContentLength;

					var contentStream = await response.Content
						.ReadAsStreamAsync(this.cancellationToken)
						.ConfigureAwait(false);

					await using (contentStream.ConfigureAwait(false))
					{
						var fileMode = totalBytesDownloaded > 0 ? FileMode.Append : FileMode.Create;
						var fileStream = string.IsNullOrWhiteSpace(fileName)
							? Stream.Null
							: new FileStream(fileName, fileMode, FileAccess.Write, FileShare.None, bufferSize, true);
						await using (fileStream.ConfigureAwait(false))
						{
							int bytesRead;
							while ((bytesRead = await contentStream
								.ReadAsync(buffer, this.cancellationToken)
								.ConfigureAwait(false)) > 0)
							{
								await fileStream
									.WriteAsync(buffer.AsMemory(0, bytesRead), this.cancellationToken)
									.ConfigureAwait(false);

								totalBytesDownloaded += bytesRead;
								attempt = 0; // Reset retry counter once data is flowing again

								if (totalFileSize is > 0 && progress is not null)
								{
									var currentPercent = (int)((double)totalBytesDownloaded / totalFileSize.Value * 100);
									if (currentPercent != lastReportedPercent)
									{
										lastReportedPercent = currentPercent;
										progress.Report(currentPercent);
									}
								}
							}
						}
					}

					// Download completed cleanly
					this.SaveCookies();
					return true;
				}
				catch (HttpRequestException) when (attempt < maxRetries)
				{
					attempt++;
					await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), this.cancellationToken)
						.ConfigureAwait(false);
				}
			}
		}
		catch
		{
			this.TryDelete(fileName);
			throw;
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer);
		}
	}

	private void LoadCookies()
	{
		if (string.IsNullOrWhiteSpace(this.cookiesLocation))
		{
			return;
		}

		var cookieText = string.Empty;
		try
		{
			cookieText = File.ReadAllText(this.cookiesLocation);
		}
		catch (DirectoryNotFoundException)
		{
			// Deliberately ignored.
		}
		catch (FileNotFoundException)
		{
			// Deliberately ignored.
		}

		if (cookieText.Length == 0 || JsonConvert.DeserializeObject<CookieCollection>(cookieText, SerializerSettings) is not CookieCollection cookies)
		{
			return;
		}

		foreach (var cookie in cookies)
		{
			if (cookie is Cookie realCookie)
			{
				try
				{
					this.cookieContainer.Add(realCookie);
				}
				catch (CookieException ce)
				{
					LoadCookieFailed(this.logger, realCookie, ce);
				}
			}
		}

		this.previousHash = cookieText.GetHash(CookieHashType);
	}

	/// <summary>Saves all cookies to persistent storage.</summary>
	private void SaveCookies()
	{
		if (this.cookiesLocation is null)
		{
			return;
		}

		var jsonCookies = JsonConvert.SerializeObject(this.cookieContainer.GetAllCookies(), SerializerSettings);
		var hash = jsonCookies.GetHash(CookieHashType);
		if (!hash.OrdinalEquals(this.previousHash))
		{
			this.previousHash = hash;
			File.WriteAllText(this.cookiesLocation, jsonCookies);
		}
	}

	private void TryDelete(string? fileName)
	{
		if (string.IsNullOrWhiteSpace(fileName))
		{
			return;
		}

		try
		{
			File.Delete(fileName);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			FileDeleteFailed(this.logger, fileName, ex);
		}
	}
	#endregion
}