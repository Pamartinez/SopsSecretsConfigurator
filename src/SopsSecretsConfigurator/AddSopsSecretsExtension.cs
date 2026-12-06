using System;
using System.IO;
using Microsoft.Extensions.Configuration;
using SopsSecretsConfigurator.Internal;

namespace SopsSecretsConfigurator;

/// <summary>
///     Extension methods for <see cref="IConfigurationBuilder"/> to add SOPS-encrypted secrets.
/// </summary>
public static class AddSopsSecretsExtension
{
	/// <summary>
	///     Loads <c>{basePath}/sops.{environment}.json</c>, decrypted at startup with the KMS keys embedded in the file.
	///     An empty <paramref name="environment"/> falls back to <c>ASPNETCORE_ENVIRONMENT</c>. Not optional by default,
	///     so a missing or unreadable file fails fast at startup.
	/// </summary>
	/// <param name="configBuilder">The <see cref="IConfigurationBuilder"/> to add the secrets file to.</param>
	/// <param name="basePath">The folder containing the secrets file. Defaults to "Secrets".</param>
	/// <param name="environment">The environment name. If null or empty, will be read from the "ASPNETCORE_ENVIRONMENT" environment variable.</param>
	/// <param name="optional">Whether the file is optional. Defaults to false.</param>
	/// <param name="reloadOnChange">Whether the configuration should be reloaded when the file changes. Defaults to true.</param>
	/// <returns>The <see cref="IConfigurationBuilder"/> for method chaining.</returns>
	public static IConfigurationBuilder AddSopsSecrets(
		this IConfigurationBuilder configBuilder,
		string basePath = "Secrets",
		string? environment = null,
		bool optional = false,
		bool reloadOnChange = true)
	{
		if (string.IsNullOrEmpty(environment)) environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");

		string path = Path.Combine(basePath, $"sops.{environment}.json");

		configBuilder.Add<SopsJsonConfigurationSource>(o =>
		{
			o.Path = path;
			o.Optional = optional;
			o.ReloadOnChange = reloadOnChange;
			o.ResolveFileProvider();
		});

		return configBuilder;
	}

	/// <summary>
	///     Loads the SOPS secrets file configured through <see cref="SopsSecretsOptions"/>.
	///     Same behavior as <see cref="AddSopsSecrets(IConfigurationBuilder, string, string, bool, bool)"/>.
	/// </summary>
	/// <param name="configBuilder">The <see cref="IConfigurationBuilder"/> to add the secrets file to.</param>
	/// <param name="configure">Sets the options; unset values keep their defaults.</param>
	/// <returns>The <see cref="IConfigurationBuilder"/> for method chaining.</returns>
	/// <example>
	///     <code>
	///     builder.Configuration.AddSopsSecrets(o =>
	///     {
	///         o.Environment = "Dev";
	///         o.ReloadOnChange = false;
	///     });
	///     </code>
	/// </example>
	public static IConfigurationBuilder AddSopsSecrets(
		this IConfigurationBuilder configBuilder,
		Action<SopsSecretsOptions> configure)
	{
		if (configure == null) throw new ArgumentNullException(nameof(configure));

		var options = new SopsSecretsOptions();
		configure(options);

		return configBuilder.AddSopsSecrets(options.BasePath, options.Environment, options.Optional, options.ReloadOnChange);
	}
}
