namespace SopsSecretsConfigurator;

/// <summary>
///     Options for <see cref="AddSopsSecretsExtension.AddSopsSecrets(Microsoft.Extensions.Configuration.IConfigurationBuilder, System.Action{SopsSecretsOptions})"/>.
/// </summary>
public sealed class SopsSecretsOptions
{
	/// <summary>The folder containing the secrets file. Defaults to "Secrets".</summary>
	public string BasePath { get; set; } = "Secrets";

	/// <summary>The environment name. If null or empty, will be read from the "ASPNETCORE_ENVIRONMENT" environment variable.</summary>
	public string? Environment { get; set; }

	/// <summary>Whether the file is optional. Defaults to false.</summary>
	public bool Optional { get; set; }

	/// <summary>Whether the configuration should be reloaded when the file changes. Defaults to true.</summary>
	public bool ReloadOnChange { get; set; } = true;
}
