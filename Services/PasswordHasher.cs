using System.Security.Cryptography;
using System.Text;

namespace Cinechive.Services
{
    /// <summary>
    /// PBKDF2 (SHA-256, 100.000 iterasyon) ile şifre hash'leme.
    /// Her kullanıcı için 16 baytlık rastgele salt üretilir; veri tabanında
    /// hash (32 bayt) ve salt ayrı sütunlarda saklanır. Açık metin şifre hiçbir yerde tutulmaz.
    /// </summary>
    public class PasswordHasher
    {
        public const int SaltSize = 16;        // 128 bit
        public const int HashSize = 32;        // 256 bit
        public const int Iterations = 100_000; // OWASP önerisine yakın asgari değer

        /// <summary>Yeni şifre için (hash, salt) çifti üretir.</summary>
        public (byte[] Hash, byte[] Salt) HashPassword(string password)
        {
            ArgumentNullException.ThrowIfNull(password);
            byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
            byte[] hash = Derive(password, salt);
            return (hash, salt);
        }

        /// <summary>Girilen şifreyi saklanan salt ile yeniden hash'leyip sabit zamanlı karşılaştırır.</summary>
        public bool VerifyPassword(string password, byte[] storedHash, byte[] storedSalt)
        {
            if (string.IsNullOrEmpty(password) || storedHash.Length != HashSize || storedSalt.Length == 0)
            {
                return false;
            }

            byte[] computed = Derive(password, storedSalt);
            // FixedTimeEquals: karşılaştırma süresi farkından bilgi sızmasını (timing attack) önler
            return CryptographicOperations.FixedTimeEquals(computed, storedHash);
        }

        private static byte[] Derive(string password, byte[] salt)
        {
            return Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                salt,
                Iterations,
                HashAlgorithmName.SHA256,
                HashSize);
        }
    }
}
