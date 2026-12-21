namespace RobinHood70.ChromeDiff;

using System;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.IO;
using System.Text.Encodings.Web;
using System.Threading;
using Microsoft.Win32;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Support.UI;
using RobinHood70.ChromeDiff.Properties;
using RobinHood70.HoodBotPlugins;

[Export(typeof(IPlugin))]
[ExportMetadata("DisplayName", "Chrome")]
public class Diff : IDiffViewer, IDisposable
{
	// This version does things the "right way" by filling in the edit form and clicking the diff button. This is more tolerant of changes in the wiki form, but it requires waiting for the form to load. Note, however, that it does not tolerate changes massive changes, like  Another approach would be to craft the POST request directly, like IeDiff does, which is faster but more brittle. It's unclear if this will be possible with Selenium.
	#region Fields
	private bool disposed;
	private ChromeDriver? driver;
	private int windowCount;
	#endregion

	#region Public Properties
	public string Name => Resources.Name;
	#endregion

	#region Public Methods
	public void Compare(DiffContent diff)
	{
		ObjectDisposedException.ThrowIf(this.disposed, this);
		ArgumentNullException.ThrowIfNull(diff);
		if (diff.EditPath is null)
		{
			throw new ArgumentException("EditPath cannot be null.", nameof(diff));
		}

		// Launch Chrome maximized.
		var options = new ChromeOptions();
		options.AddArgument(Path.Combine($"--user-data-dir={diff.UserFolder}", this.Name));
		options.AddArgument("--start-maximized");
		if (diff.UserAgent is not null)
		{
			options.AddArgument($"--user-agent={diff.UserAgent}");
		}

		var launched = false;
		while (!launched)
		{
			try
			{
				this.driver = new ChromeDriver(options);
				launched = true;
			}
			catch (InvalidOperationException ex)
			{
				Debug.WriteLine($"Failed to launch Chrome, trying again in 5 seconds: {ex.Message}");
				Thread.Sleep(5000);
			}
			catch (WebDriverException ex)
			{
				throw new InvalidOperationException("Failed to launch Chrome. Make sure Chrome is installed and the ChromeDriver is available.", ex);
			}
		}

		if (this.driver is null)
		{
			// Lets the compiler know that driver is not null below.
			throw new InvalidOperationException("Failed to launch Chrome.");
		}

		// Navigate to the edit page.
		this.driver.Navigate().GoToUrl(diff.EditPath);
		this.windowCount = this.driver.WindowHandles.Count;
		this.FillForm(this.driver, diff);
		var diffButton = this.driver.FindElement(By.Id("wpDiff"));
		diffButton?.Submit();
	}

	public void Dispose()
	{
		// Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
		this.Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	public bool Validate()
	{
		if (!OperatingSystem.IsWindows())
		{
			return true; // Blindly trust Chrome is installed on non-Windows platforms.
		}

		const string registryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
		using var machineKey = Registry.LocalMachine.OpenSubKey(registryPath);
		if (machineKey is not null)
		{
			return true;
		}

		using var userKey = Registry.CurrentUser.OpenSubKey(registryPath);
		return userKey is not null;
	}

	[DebuggerStepThrough]
	public void Wait()
	{
		if (this.driver is null)
		{
			return;
		}

		var pageWait = new WebDriverWait(this.driver, TimeSpan.FromDays(1));
		try
		{
			pageWait.Until(drv => drv.WindowHandles.Count < this.windowCount);
		}
		catch (WebDriverException)
		{
			// Deliberately ignored.
		}
		finally
		{
			this.driver.Quit();
			this.driver = null;
		}
	}
	#endregion

	#region Protected Virtual Methods
	protected virtual void Dispose(bool disposing)
	{
		if (!this.disposed)
		{
			if (disposing)
			{
				this.driver?.Dispose();
			}

			this.driver = null;
			this.disposed = true;
		}
	}
	#endregion

	#region Private Methods
	private void FillForm(ChromeDriver js, DiffContent diff)
	{
		var textBox = this.WaitForElement(By.Id("wpTextbox1"));
		textBox.Clear();
		var encodedText = JavaScriptEncoder.Default.Encode(diff.Text);
		js.ExecuteScript("arguments[0].value = '" + encodedText + "';", textBox);

		var summaryBox = this.WaitForElement(By.Id("wpSummary"));
		summaryBox.Clear();
		encodedText = JavaScriptEncoder.Default.Encode(diff.EditSummary);
		js.ExecuteScript("arguments[0].value = '" + encodedText + "';", summaryBox);
		if (diff.IsMinor)
		{
			try
			{
				var minorBox = js.FindElement(By.Id("wpMinoredit"));
				minorBox.Click();
			}
			catch (NoSuchElementException)
			{
				// This is possible if the bot is logged out currently, in which case the minor edit checkbox is not available. Ignore it and continue.
			}
		}
	}

	private IWebElement WaitForElement(By condition)
	{
		Debug.Assert(condition is not null, "Condition is null.");
		Debug.Assert(this.driver is not null, "Driver is null.");

		var wait = new WebDriverWait(this.driver, TimeSpan.FromSeconds(10));
		return wait.Until(drv =>
		{
			try
			{
				var el = drv.FindElement(condition);
				return el.Displayed ? el : null;
			}
			catch (NoSuchElementException)
			{
				return null;
			}
		});
	}
	#endregion
}