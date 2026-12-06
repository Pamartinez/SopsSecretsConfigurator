using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using Amazon;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using Amazon.Runtime;
using Amazon.Runtime.Credentials;

namespace SopsSecretsConfigurator.Internal;

/// <inheritdoc/>
internal sealed class DataKeySource : IDataKeySource
{
	/// <inheritdoc/>
	public bool TryGetDataKey(Kms kms, List<Exception> exceptions, out byte[]? dataKey)
	{
		// Default credentials first (ECS tasks, EC2 instance profiles), then the file's aws_profile if set.
		var configs = new List<AmazonKeyManagementServiceConfig> { new() };
		if (!string.IsNullOrEmpty(kms.AwsProfile)) configs.Add(new AmazonKeyManagementServiceConfig { Profile = new Profile(kms.AwsProfile) });

		for (int i = 0; i < configs.Count; i++)
		{
			bool isLastAttempt = i == configs.Count - 1;
			try
			{
				byte[]? decrypted = DecryptDataKey(configs[i], kms);
				if (decrypted != null)
				{
					dataKey = decrypted;
					return true;
				}
			}
			catch (Exception e) when (isLastAttempt)
			{
				exceptions.Add(e);
			}
			catch
			{
				// An earlier attempt failed; try the next config.
			}
		}

		dataKey = null;
		return false;
	}

	private static byte[]? DecryptDataKey(AmazonKeyManagementServiceConfig kmsConfig, Kms kms)
	{
		var request = new DecryptRequest
		{
			CiphertextBlob = new MemoryStream(Convert.FromBase64String(kms.Enc)),
			KeyId = kms.Arn
		};

		string regionString = Arn.Parse(kms.Arn).Region;
		RegionEndpoint? region = !string.IsNullOrWhiteSpace(regionString) ? RegionEndpoint.GetBySystemName(regionString) : null;

		AWSCredentials awsCreds = DefaultAWSCredentialsIdentityResolver.GetCredentials(kmsConfig);
		if (!string.IsNullOrEmpty(kms.Role)) awsCreds = new AssumeRoleAWSCredentials(awsCreds, kms.Role, nameof(SopsSecretsConfigurator));

		using var kmsClient = new AmazonKeyManagementServiceClient(awsCreds, region);
		DecryptResponse? response = kmsClient.DecryptAsync(request).GetAwaiter().GetResult();

		return response != null && response.HttpStatusCode == HttpStatusCode.OK ? response.Plaintext.ToArray() : null;
	}
}
