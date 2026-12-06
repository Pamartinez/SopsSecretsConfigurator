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

	private static SopsJsonConfigurationProvider CreateProvider(string fileName, IDataKeySource keySource) =>
		new(new SopsJsonConfigurationSource
		{
			Path = fileName,
			FileProvider = new PhysicalFileProvider(Path.Combine(AppContext.BaseDirectory, "TestData"))
		}, keySource);

	private static void AssertTestValue(SopsJsonConfigurationProvider provider)
	{
		Assert.True(provider.TryGet("level1Key1:level2Key1", out string? value));
		Assert.Equal("test value", value);
		Assert.True(provider.TryGet("LEVEL1KEY1:level2Key1", out string? caseInsensitive));
		Assert.Equal("test value", caseInsensitive);
	}

	/// <summary>Returns the given keys in order, one per call; a null key, or running out, means that KMS entry failed.</summary>
	private sealed class FakeDataKeySource : IDataKeySource
	{
		private readonly Queue<byte[]?> _keys;

		public FakeDataKeySource(params byte[]?[] keys) => _keys = new Queue<byte[]?>(keys);

		public int Calls { get; private set; }

		public bool TryGetDataKey(Kms kms, List<Exception> exceptions, out byte[]? dataKey)
		{
			Calls++;
			dataKey = _keys.Count > 0 ? _keys.Dequeue() : null;
			return dataKey != null;
		}
	}
}
