using System.Text;

namespace EnsembleRoot.Common.Utils;

public static class Passwords
{
	// NFC, so the same password typed on any OS gives the same bytes
	public static byte[] GetBytes(string password) =>
		Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC));
}
