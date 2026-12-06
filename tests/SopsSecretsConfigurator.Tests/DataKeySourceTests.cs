using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using SopsSecretsConfigurator.Internal;
using Xunit;

namespace SopsSecretsConfigurator.Tests;

public class DataKeySourceTests
{
	private const string ValidArn = "arn:aws:kms:us-east-1:111122223333:key/test";

	// These inputs fail before any AWS call, so the tests need no credentials or network.
	[Fact]
	public void InvalidEncryptedKey_NoProfile_ReturnsNullAndRecordsTheError()
	{
		var errors = new List<Exception>();

		byte[]? key = DataKeySource.GetDataKey(new Kms { Arn = ValidArn, Enc = "not base64!" }, errors);

		Assert.Null(key);
		Assert.IsType<FormatException>(Assert.Single(errors));
	}

	[Fact]
	public void InvalidEncryptedKey_WithProfile_TriesBothButRecordsOnlyTheLastError()
	{
		var errors = new List<Exception>();

		byte[]? key = DataKeySource.GetDataKey(new Kms { Arn = ValidArn, Enc = "not base64!", AwsProfile = "some-profile" }, errors);

		Assert.Null(key);
		Assert.IsType<FormatException>(Assert.Single(errors));
	}

	[Fact]
	public void InvalidArn_ReturnsNullAndRecordsTheError()
	{
		var errors = new List<Exception>();

		byte[]? key = DataKeySource.GetDataKey(new Kms { Arn = "not-an-arn", Enc = "Zmlyc3Q=" }, errors);

		Assert.Null(key);
		Assert.Single(errors);
	}

	[Fact]
	public void KeepsErrorsAlreadyInTheList()
	{
		var earlier = new InvalidOperationException("earlier key");
		var errors = new List<Exception> { earlier };

		DataKeySource.GetDataKey(new Kms { Arn = ValidArn, Enc = "not base64!" }, errors);

		Assert.Equal(2, errors.Count);
		Assert.Same(earlier, errors[0]);
	}

	/// <summary>
	///     Decrypts a real SOPS file through AWS KMS. Runs only when SOPS_TEST_FILE points to a SOPS-encrypted JSON file
	///     and the machine has AWS credentials that can decrypt it; skipped otherwise.
	/// </summary>
	[RealKmsFact]
	public void RealSopsFile_DecryptsEveryValue()
	{
		string file = Environment.GetEnvironmentVariable(RealKmsFactAttribute.FileVariable)!;
		string environment = Path.GetFileNameWithoutExtension(file).Substring("sops.".Length);

		IConfigurationRoot config = new ConfigurationBuilder()
			.AddSopsSecrets(Path.GetDirectoryName(file)!, environment, reloadOnChange: false)
			.Build();

		List<KeyValuePair<string, string?>> values = config.AsEnumerable().Where(p => p.Value != null).ToList();
		Assert.NotEmpty(values);
		Assert.DoesNotContain(values, p => p.Value!.StartsWith("ENC[", StringComparison.Ordinal));
		Assert.DoesNotContain(values, p => p.Key.StartsWith("sops:", StringComparison.OrdinalIgnoreCase));
	}
}

public sealed class RealKmsFactAttribute : FactAttribute
{
	public const string FileVariable = "SOPS_TEST_FILE";

	public RealKmsFactAttribute()
	{
		string? file = Environment.GetEnvironmentVariable(FileVariable);
		if (string.IsNullOrWhiteSpace(file) || !File.Exists(file) || !Path.GetFileName(file).StartsWith("sops.", StringComparison.Ordinal))
			Skip = $"Set {FileVariable} to a sops.{{environment}}.json file to run this test against real AWS KMS.";
	}
}
