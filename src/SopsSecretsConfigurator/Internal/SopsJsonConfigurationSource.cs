using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace SopsSecretsConfigurator.Internal;

/// <summary>
///     Extends <see cref="JsonConfigurationSource"/> with the ability to read SOPS (https://github.com/getsops/sops) files encrypted with AWS KMS keys.
/// </summary>
internal sealed class SopsJsonConfigurationSource : JsonConfigurationSource
{
	/// <inheritdoc/>
	public override IConfigurationProvider Build(IConfigurationBuilder builder)
	{
		EnsureDefaults(builder);
		return new SopsJsonConfigurationProvider(this);
	}
}
