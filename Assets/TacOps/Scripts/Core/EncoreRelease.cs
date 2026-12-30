using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace TacOps.Updates
{
    // Shared by the player and the standalone updater. Never accept a download
    // location, command line or public key from the release service.
    [Serializable]
    public sealed class EncoreRelease
    {
        public const string Repository = "https://github.com/Chhhhhhhhhhhhhhh/breach-complex-fps";
        public const string Feed = Repository + "/releases/latest/download/Encore-Win64.json";
        public const int Limit = 1024 * 1024;
        public const string PublicKey = "xmJe7w8PLKFsOlap0yWcdVWV7Hx0p9duYzq8un7icKyd35+2TMUWZUWeOrowqChYXR2HnbGTy61PCJHz0nQ3fuTFs1/F99fSCGKxklCaXSeKfhxSP92NcQCDkkrf+JjnxvH/b2h4fmTdjYc0QaTuTOlR2vjqtpkpWKYWE0HPQlYX0ZZCNJ+GZON0iZKFAxY4bbUC18bAfvsxA3G2wCSUA17eRpjnC1isa9f2C0YwhvJXjA/yd4y8SLPHIerpeKr8V3lRyYSirj0aNhNXkXha0RRYtMvmONaJWsWZ8qifK8e1n38Q+rLirQztUA6Gj4zGBSdkFcjILm3vgjTogLW7L3C5GRWR0YyeAxROSXr0OUEqY6YIlNKj0D36wDKn60ft/wLLBRL2li93NOW8SmvJoQ7PHC7ldx9jjKzHJ7nzh2oOveDAmUK6wQ3w4XClkJZ7KRm47EAh31r7zqon3MxgKUKRc64Zo/5wEw11Teb2GWcMpM8+RANKcAzuxCMb6Qs9";
        public const string Tool = "EncoreUpdate.exe";
        public const string Player = "IronKillhouse.exe";
        public const string Runtime = "IronKillhouse_Data/Managed/TacOps.Runtime.dll";
        public const string Work = ".encore-update";

        [Serializable] public sealed class Entry
        {
            public string name, hash;
            public string basis;
            public long bytes, offset, packed;
            public int method;
        }

        [Serializable] public sealed class Envelope
        {
            public string payload, signature;
        }

        public string product, version, previous, hash, zh, en;
        public long bytes, estimate;
        public long patchBytes;
        public string patchHash;
        public Entry[] files, retired;

        public string ArchiveUrl()
        {
            return Repository + "/releases/download/v" + version + "/IronKillhouse_Encore_" + version + "_Win64.zip";
        }

        static T ReadJson<T>(string text)
        {
#if ENCORE_UPDATER
            return new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<T>(text);
#else
            return UnityEngine.JsonUtility.FromJson<T>(text);
#endif
        }

        public static EncoreRelease Read(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > Limit) throw new InvalidDataException();
            var env = ReadJson<Envelope>(Encoding.UTF8.GetString(data));
            byte[] payload = Convert.FromBase64String(env.payload);
            using (var rsa = RSA.Create())
            {
                rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(PublicKey),
                    Exponent = new byte[] {1, 0, 1} });
                if (!rsa.VerifyData(payload, Convert.FromBase64String(env.signature),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) throw new CryptographicException();
            }
            var release = ReadJson<EncoreRelease>(Encoding.UTF8.GetString(payload));
            Version v;
            if (release == null || release.product != "Encore.Win64.1" ||
                !Version.TryParse(release.version, out v) || v.Build < 0 || v.Revision >= 0 ||
                v.ToString() != release.version || release.bytes <= 0 || release.bytes > 2147483648L ||
                release.files == null || release.files.Length < 3 || release.files.Length > 4096 ||
                release.retired == null) throw new InvalidDataException();
            return release;
        }

        public bool NewerThan(string installed)
        {
            Version current;
            return Version.TryParse(installed, out current) && new Version(version) > current;
        }

        public bool CanApplyTo(string installed)
        {
            return version==installed || NewerThan(installed);
        }
    }
}
