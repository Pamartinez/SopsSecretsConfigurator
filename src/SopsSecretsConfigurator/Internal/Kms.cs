namespace SopsSecretsConfigurator.Internal;

/// <summary>
///     One entry of the <c>sops.kms</c> section of a SOPS-encrypted JSON file.
/// </summary>
internal sealed class Kms
{
	/// <summary>The ARN of the KMS key.</summary>
	public string Arn { get; set; } = null!;

	/// <summary>The base64 data key, encrypted with the KMS key.</summary>
	public string Enc { get; set; } = null!;

	/// <summary>The AWS profile to fall back to when the default credentials cannot decrypt.</summary>
	public string? AwsProfile { get; set; }

	/// <summary>The ARN of an IAM role to assume before decrypting.</summary>
	public string? Role { get; set; }
}
