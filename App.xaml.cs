using AutoServe.Data;
using Microsoft.Extensions.Logging;

namespace AutoServe;

public partial class App : Application
{
	private readonly DatabaseInitializer _databaseInitializer;
	private readonly ILogger<App> _logger;
	private readonly Task _initializationTask;

	public App(DatabaseInitializer databaseInitializer, ILogger<App> logger)
	{
		_databaseInitializer = databaseInitializer;
		_logger = logger;
		InitializeComponent();
		_initializationTask = InitializeDatabaseAsync();
	}

	private async Task InitializeDatabaseAsync()
	{
		await _databaseInitializer.InitializeAsync();
		await AppendStartupLogAsync("Database initialization completed successfully.");
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new MainPage()) { Title = "AutoServe" };
		_ = ReportInitializationFailureAsync(window);
		return window;
	}

	private async Task ReportInitializationFailureAsync(Window window)
	{
		try
		{
			await _initializationTask;
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "The database could not be initialized.");
			await AppendStartupLogAsync($"Database initialization FAILED: {exception}");

			await MainThread.InvokeOnMainThreadAsync(async () =>
			{
				if (window.Page is not null)
				{
					await window.Page.DisplayAlertAsync(
						"Database initialization failed",
						$"{exception.Message}\n\nSee the startup log for details.",
						"OK");
				}
			});
		}
	}

	private static async Task AppendStartupLogAsync(string message)
	{
		try
		{
			var logPath = Path.Combine(FileSystem.AppDataDirectory, "startup.log");
			var line = $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}";
			await File.AppendAllTextAsync(logPath, line);
		}
		catch
		{
			// Logging must never prevent the app from starting.
		}
	}
}
