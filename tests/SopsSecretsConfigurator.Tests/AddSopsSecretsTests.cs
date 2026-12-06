using System;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using SopsSecretsConfigurator.Internal;
using Xunit;

namespace SopsSecretsConfigurator.Tests;

// Tests mutate ASPNETCORE_ENVIRONMENT, so they must not run in parallel.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EnvironmentVariableCollection
{
	public const string Name = "EnvironmentVariables";
}

[Collection(EnvironmentVariableCollection.Name)]
public sealed class AddSopsSecretsTests : IDisposable
{
	private const string EnvVar = "ASPNETCORE_ENVIRONMENT";

	private readonly string? _savedEnv = Environment.GetEnvironmentVariable(EnvVar);
	private readonly string _dir = Path.Combine(Path.GetTempPath(), "ssc-tests-" + Guid.NewGuid().ToString("N"));

	public AddSopsSecretsTests()
	{
		Directory.CreateDirectory(Path.Combine(_dir, "Secrets"));
		Environment.SetEnvironmentVariable(EnvVar, null);
	}

	public void Dispose()
	{
		Environment.SetEnvironmentVariable(EnvVar, _savedEnv);
		Directory.Delete(_dir, true);
	}

	[Theory]
	[InlineData("Secrets", "Dev", "sops.Dev.json")]
	[InlineData("Config/Keys", "Production", "sops.Production.json")]
	public void AddsSourceWithPathAndFlags(string basePath, string environment, string expectedFile)
	{
		SopsJsonConfigurationSource source = SingleSource(new ConfigurationBuilder().AddSopsSecrets(basePath, environment, true, false));

		Assert.Equal(Path.Combine(basePath, expectedFile), source.Path);
		Assert.True(source.Optional);
		Assert.False(source.ReloadOnChange);
	}

	[Fact]
	public void DefaultsAreRequiredAndReloadOnChange()
	{
		SopsJsonConfigurationSource source = SingleSource(new ConfigurationBuilder().AddSopsSecrets(environment: "Dev"));

		Assert.Equal(Path.Combine("Secrets", "sops.Dev.json"), source.Path);
		Assert.False(source.Optional);
		Assert.True(source.ReloadOnChange);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void EmptyEnvironmentFallsBackToAspNetCoreEnvironment(string? environment)
	{
		Environment.SetEnvironmentVariable(EnvVar, "Staging");

		SopsJsonConfigurationSource source = SingleSource(new ConfigurationBuilder().AddSopsSecrets(environment: environment));

		Assert.Equal(Path.Combine("Secrets", "sops.Staging.json"), source.Path);
	}

	[Fact]
	public void ExplicitEnvironmentWinsOverAspNetCoreEnvironment()
	{
		Environment.SetEnvironmentVariable(EnvVar, "Staging");

		SopsJsonConfigurationSource source = SingleSource(new ConfigurationBuilder().AddSopsSecrets(environment: "Dev"));

		Assert.Equal(Path.Combine("Secrets", "sops.Dev.json"), source.Path);
	}

	[Fact]
	public void MissingRequiredFileFailsAtBuild()
	{
		IConfigurationBuilder builder = new ConfigurationBuilder().SetBasePath(_dir).AddSopsSecrets(environment: "Dev", reloadOnChange: false);

		Assert.Throws<FileNotFoundException>(() => builder.Build());
	}

	[Fact]
	public void MissingOptionalFileIsSkipped()
	{
		IConfigurationRoot config = new ConfigurationBuilder().SetBasePath(_dir).AddSopsSecrets(environment: "Dev", optional: true, reloadOnChange: false).Build();

		Assert.Empty(config.AsEnumerable());
	}

	[Fact]
	public void LoadsFileRelativeToBuilderBasePath()
	{
		File.Copy(Path.Combine(AppContext.BaseDirectory, "TestData", "testsettings.nosops.json"), Path.Combine(_dir, "Secrets", "sops.Dev.json"));

		IConfigurationRoot config = new ConfigurationBuilder().SetBasePath(_dir).AddSopsSecrets(environment: "Dev", reloadOnChange: false).Build();

		Assert.Equal("test value", config["level1Key1:level2Key1"]);
	}

	[Fact]
	public void OptionsOverloadUsesConfiguredValues()
	{
		SopsJsonConfigurationSource source = SingleSource(new ConfigurationBuilder().AddSopsSecrets(o =>
		{
			o.BasePath = "Keys";
			o.Environment = "Dev";
			o.Optional = true;
			o.ReloadOnChange = false;
		}));

		Assert.Equal(Path.Combine("Keys", "sops.Dev.json"), source.Path);
		Assert.True(source.Optional);
		Assert.False(source.ReloadOnChange);
	}

	[Fact]
	public void OptionsOverloadKeepsDefaults()
	{
		Environment.SetEnvironmentVariable(EnvVar, "Staging");

		SopsJsonConfigurationSource source = SingleSource(new ConfigurationBuilder().AddSopsSecrets(_ => { }));

		Assert.Equal(Path.Combine("Secrets", "sops.Staging.json"), source.Path);
		Assert.False(source.Optional);
		Assert.True(source.ReloadOnChange);
	}

	[Fact]
	public void OptionsOverloadNullConfigureThrows() =>
		Assert.Throws<ArgumentNullException>(() => new ConfigurationBuilder().AddSopsSecrets((Action<SopsSecretsOptions>)null!));

	private static SopsJsonConfigurationSource SingleSource(IConfigurationBuilder builder) =>
		Assert.Single(builder.Sources.OfType<SopsJsonConfigurationSource>());
}
