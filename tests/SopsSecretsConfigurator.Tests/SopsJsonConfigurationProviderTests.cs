using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.FileProviders;
using SopsSecretsConfigurator.Internal;
using Xunit;

namespace SopsSecretsConfigurator.Tests;

public class SopsJsonConfigurationProviderTests
{
	private static readonly byte[] TestFileDataKey = Convert.FromBase64String("JcLrfbsv2k2rcfXzcwWaw5Tbarylk6tNR22ZBUC8oA4=");

	[Fact]
	public void Load_NonSopsFile_Succeeds()
	{
		SopsJsonConfigurationProvider provider = CreateProvider("testsettings.nosops.json", new FakeDataKeySource());
		provider.Load();

		AssertTestValue(provider);
	}

	[Fact]
	public void Load_SopsFile_DecryptsWithFirstKeyThatWorks()
	{
		var keySource = new FakeDataKeySource(null, TestFileDataKey);
		SopsJsonConfigurationProvider provider = CreateProvider("testsettings.sops.json", keySource);
		provider.Load();

		AssertTestValue(provider);
		Assert.Equal(2, keySource.Calls);
	}

	[Fact]
	public void Load_SopsFile_SopsMetadataRemoved()
	{
		SopsJsonConfigurationProvider provider = CreateProvider("testsettings.sops.json", new FakeDataKeySource(TestFileDataKey));
		provider.Load();

		Assert.False(provider.TryGet(SopsJsonConfigurationProvider.SopsKey, out _));
		Assert.False(provider.TryGet($"{SopsJsonConfigurationProvider.SopsKey}:kms:0:arn", out _));
	}

	[Fact]
	public void Load_SopsFileNoGoodKey_Fails()
	{
		SopsJsonConfigurationProvider provider = CreateProvider("testsettings.sops.json", new FakeDataKeySource());

		var thrown = Assert.Throws<InvalidDataException>(() => provider.Load());
		Assert.IsType<AggregateException>(thrown.InnerException);
	}

	[Fact]
	public void Load_SopsFileWrongKey_Fails()
	{
		SopsJsonConfigurationProvider provider = CreateProvider("testsettings.sops.json", new FakeDataKeySource(new byte[32]));

		Assert.Throws<InvalidDataException>(() => provider.Load());
	}

	[Fact]
	public void Load_SopsFile_ReadsEveryKmsEntryWithOptionalFields()
	{
		var keySource = new FakeDataKeySource();
		SopsJsonConfigurationProvider provider = CreateProvider("testsettings.sops.mixed.json", keySource);

		Assert.Throws<InvalidDataException>(() => provider.Load());

		Assert.Equal(2, keySource.Received.Count);
		Kms first = keySource.Received[0];
		Assert.Equal("arn:aws:kms:us-east-1:111122223333:key/first", first.Arn);
		Assert.Equal("Zmlyc3Q=", first.Enc);
		Assert.Equal("first-profile", first.AwsProfile);
		Assert.Equal("arn:aws:iam::111122223333:role/first-role", first.Role);
		Kms second = keySource.Received[1];
		Assert.Equal("arn:aws:kms:us-east-2:111122223333:key/second", second.Arn);
		Assert.Null(second.AwsProfile);
		Assert.Null(second.Role);
	}

	[Fact]
	public void Load_SopsFile_KeepsPlainAndEmptyValues()
	{
		SopsJsonConfigurationProvider provider = CreateProvider("testsettings.sops.mixed.json", new FakeDataKeySource(TestFileDataKey));
		provider.Load();

		AssertTestValue(provider);
		Assert.True(provider.TryGet("level1Key1:plainKey", out string? plain));
		Assert.Equal("plain value", plain);
		Assert.True(provider.TryGet("emptyKey", out string? empty));
		Assert.Equal(string.Empty, empty);
		Assert.False(provider.TryGet("sops:version", out _));
	}

	[Fact]
	public void Load_SopsFileNoGoodKey_ReportsEveryCollectedError()
	{
		var keyError = new InvalidOperationException("kms denied");
		SopsJsonConfigurationProvider provider = CreateProvider("testsettings.sops.json", new FakeDataKeySource { ErrorToRecord = keyError });

		var thrown = Assert.Throws<InvalidDataException>(() => provider.Load());

		var aggregate = Assert.IsType<AggregateException>(thrown.InnerException);
		Assert.Contains("testsettings.sops.json", aggregate.Message);
		Assert.Equal(5, aggregate.InnerExceptions.Count);
		Assert.All(aggregate.InnerExceptions, e => Assert.Same(keyError, e));
	}

	private static SopsJsonConfigurationProvider CreateProvider(string fileName, FakeDataKeySource keySource) =>
		new(new SopsJsonConfigurationSource
		{
			Path = fileName,
			FileProvider = new PhysicalFileProvider(Path.Combine(AppContext.BaseDirectory, "TestData"))
		}, keySource.GetDataKey);

	private static void AssertTestValue(SopsJsonConfigurationProvider provider)
	{
		Assert.True(provider.TryGet("level1Key1:level2Key1", out string? value));
		Assert.Equal("test value", value);
		Assert.True(provider.TryGet("LEVEL1KEY1:level2Key1", out string? caseInsensitive));
		Assert.Equal("test value", caseInsensitive);
	}

	/// <summary>Returns the given keys in order, one per call; a null key, or running out, means that KMS entry failed.</summary>
	private sealed class FakeDataKeySource
	{
		private readonly Queue<byte[]?> _keys;

		public FakeDataKeySource(params byte[]?[] keys) => _keys = new Queue<byte[]?>(keys);

		public int Calls { get; private set; }

		public List<Kms> Received { get; } = new();

		/// <summary>Added to the error list on every failed call, like a real KMS failure.</summary>
		public Exception? ErrorToRecord { get; set; }

		public byte[]? GetDataKey(Kms kms, ICollection<Exception> exceptions)
		{
			Calls++;
			Received.Add(kms);
			byte[]? key = _keys.Count > 0 ? _keys.Dequeue() : null;
			if (key == null && ErrorToRecord != null) exceptions.Add(ErrorToRecord);
			return key;
		}
	}
}
