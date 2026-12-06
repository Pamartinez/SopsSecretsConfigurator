using System;
using System.Collections.Generic;

namespace SopsSecretsConfigurator.Internal;

/// <summary>
///     A source for retrieving the data key used to decrypt values.
/// </summary>
internal interface IDataKeySource
{
	/// <summary>
	///     Attempts to recover the data key from the KMS metadata.
	/// </summary>
	/// <param name="kms">The KMS entry from the SOPS-encrypted file.</param>
	/// <param name="exceptions">Internal exceptions are appended to this.</param>
	/// <param name="dataKey">The decrypted data key.</param>
	/// <returns>True if a data key was successfully decrypted.</returns>
	bool TryGetDataKey(Kms kms, List<Exception> exceptions, out byte[]? dataKey);
}
