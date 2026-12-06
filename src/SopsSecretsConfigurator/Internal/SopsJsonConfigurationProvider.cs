using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Extensions.Configuration.Json;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace SopsSecretsConfigurator.Internal;

/// <summary>
///     Extends <see cref="JsonConfigurationProvider"/> with the ability to read SOPS files encrypted with AWS KMS keys.
/// </summary>
internal sealed class SopsJsonConfigurationProvider : JsonConfigurationProvider
{
	internal const string SopsKey = "sops";
	private const string EncPrefix = "ENC[AES256_GCM,";

	private readonly Func<Kms, ICollection<Exception>, byte[]?> _getDataKey;

	public SopsJsonConfigurationProvider(JsonConfigurationSource source) : this(source, DataKeySource.GetDataKey)
	{
	}

	internal SopsJsonConfigurationProvider(JsonConfigurationSource source, Func<Kms, ICollection<Exception>, byte[]?> getDataKey) : base(source) =>
		_getDataKey = getDataKey;

	/// <inheritdoc/>
	public override void Load(Stream stream)
	{
		base.Load(stream);

		List<Kms> kmsList = LoadKmsMetadata();
		if (kmsList.Count == 0) return;

		var exceptions = new List<Exception>();

		foreach (Kms kms in kmsList)
		{
			byte[]? dataKey = _getDataKey(kms, exceptions);
			if (dataKey == null) continue;

			var newData = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

			foreach (KeyValuePair<string, string?> datum in Data)
			{
				if (datum.Key.Equals(SopsKey, StringComparison.OrdinalIgnoreCase) ||
				    datum.Key.StartsWith(SopsKey + ":", StringComparison.OrdinalIgnoreCase))
					continue;

				newData[datum.Key] = datum.Value != null && datum.Value.StartsWith(EncPrefix, StringComparison.Ordinal)
					? Decrypt(datum.Value, dataKey, datum.Key)
					: datum.Value;
			}

			Data = new ReadOnlyDictionary<string, string?>(newData);
			return;
		}

		throw new AggregateException($"Unable to decrypt the data key for any KMS key specified in {Source.Path}", exceptions);
	}

	private List<Kms> LoadKmsMetadata()
	{
		var kmsList = new List<Kms>();

		while (Data.TryGetValue($"{SopsKey}:kms:{kmsList.Count}:arn", out string? arn))
		{
			string basePath = $"{SopsKey}:kms:{kmsList.Count}:";
			Data.TryGetValue(basePath + "aws_profile", out string? awsProfile);
			Data.TryGetValue(basePath + "role", out string? role);

			kmsList.Add(new Kms
			{
				Arn = arn!,
				Enc = Data[basePath + "enc"]!,
				AwsProfile = awsProfile,
				Role = role
			});
		}

		return kmsList;
	}

	private static string Decrypt(string sopsEncryptedValue, byte[] dataKey, string path)
	{
		string[] split = sopsEncryptedValue.Split(',');
		byte[] dataBytes = Convert.FromBase64String(split[1].Substring("data:".Length));
		byte[] ivBytes = Convert.FromBase64String(split[2].Substring("iv:".Length));
		byte[] tagBytes = Convert.FromBase64String(split[3].Substring("tag:".Length));

		var cipher = new GcmBlockCipher(new AesEngine());
		// SOPS authenticates each value with its key path plus a trailing colon as associated data.
		var parameters = new AeadParameters(new KeyParameter(dataKey), 128, ivBytes, Encoding.UTF8.GetBytes($"{path}:"));
		cipher.Init(false, parameters);

		byte[] input = dataBytes.Concat(tagBytes).ToArray();
		var plainBytes = new byte[cipher.GetOutputSize(input.Length)];
		int length = cipher.ProcessBytes(input, 0, input.Length, plainBytes, 0);
		cipher.DoFinal(plainBytes, length);

		return Encoding.UTF8.GetString(plainBytes);
	}
}
