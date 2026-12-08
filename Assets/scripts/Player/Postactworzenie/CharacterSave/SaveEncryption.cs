using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

public static class SaveEncryption
{
    private const string MasterKey =
        "AwPDqG62Kj8yAf+L+xRZmnA+DnFtatiZOLSF5qUnwl8=";

    private const byte FormatVersion = 1;

    private static byte[] DeriveKey(string purpose)
    {
        using (HMACSHA256 hmac = new HMACSHA256(
            Encoding.UTF8.GetBytes(MasterKey)))
        {
            return hmac.ComputeHash(
                Encoding.UTF8.GetBytes(purpose));
        }
    }

    public static byte[] Encrypt(string plainText)
    {
        byte[] encryptionKey = DeriveKey("encryption");
        byte[] authenticationKey = DeriveKey("authentication");

        using (Aes aes = Aes.Create())
        {
            aes.KeySize = 256;
            aes.Key = encryptionKey;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            aes.GenerateIV();

            byte[] plainBytes =
                Encoding.UTF8.GetBytes(plainText);

            byte[] encryptedBytes;

            using (ICryptoTransform encryptor =
                   aes.CreateEncryptor())
            {
                encryptedBytes = encryptor.TransformFinalBlock(
                    plainBytes, 0, plainBytes.Length);
            }

            byte[] payload = new byte[
                1 + aes.IV.Length + encryptedBytes.Length];

            payload[0] = FormatVersion;

            Buffer.BlockCopy(
                aes.IV, 0, payload, 1, aes.IV.Length);

            Buffer.BlockCopy(
                encryptedBytes, 0, payload,
                1 + aes.IV.Length,
                encryptedBytes.Length);

            byte[] signature;

            using (HMACSHA256 hmac =
                   new HMACSHA256(authenticationKey))
            {
                signature = hmac.ComputeHash(payload);
            }

            byte[] result =
                new byte[payload.Length + signature.Length];

            Buffer.BlockCopy(
                payload, 0, result, 0, payload.Length);

            Buffer.BlockCopy(
                signature, 0, result,
                payload.Length, signature.Length);

            return result;
        }
    }

    public static string Decrypt(byte[] data)
    {
        const int ivLength = 16;
        const int signatureLength = 32;

        if (data == null ||
            data.Length < 1 + ivLength + 16 + signatureLength)
        {
            throw new CryptographicException(
                "Invalid save file.");
        }

        int payloadLength =
            data.Length - signatureLength;

        byte[] payload = new byte[payloadLength];
        byte[] signature = new byte[signatureLength];

        Buffer.BlockCopy(
            data, 0, payload, 0, payloadLength);

        Buffer.BlockCopy(
            data, payloadLength, signature,
            0, signatureLength);

        byte[] authenticationKey =
            DeriveKey("authentication");

        byte[] expectedSignature;

        using (HMACSHA256 hmac =
               new HMACSHA256(authenticationKey))
        {
            expectedSignature = hmac.ComputeHash(payload);
        }

        if (!SignaturesMatch(
            signature, expectedSignature))
        {
            throw new CryptographicException(
                "Save file was modified or corrupted.");
        }

        if (payload[0] != FormatVersion)
        {
            throw new CryptographicException(
                "Unsupported encryption version.");
        }

        byte[] iv = new byte[ivLength];

        Buffer.BlockCopy(
            payload, 1, iv, 0, ivLength);

        int encryptedLength =
            payloadLength - 1 - ivLength;

        byte[] encryptedBytes =
            new byte[encryptedLength];

        Buffer.BlockCopy(
            payload, 1 + ivLength,
            encryptedBytes, 0, encryptedLength);

        using (Aes aes = Aes.Create())
        {
            aes.KeySize = 256;
            aes.Key = DeriveKey("encryption");
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using (ICryptoTransform decryptor =
                   aes.CreateDecryptor())
            {
                byte[] decryptedBytes =
                    decryptor.TransformFinalBlock(
                        encryptedBytes,
                        0,
                        encryptedBytes.Length);

                return Encoding.UTF8.GetString(
                    decryptedBytes);
            }
        }
    }

    private static bool SignaturesMatch(
        byte[] first, byte[] second)
    {
        if (first.Length != second.Length)
            return false;

        int difference = 0;

        for (int i = 0; i < first.Length; i++)
        {
            difference |= first[i] ^ second[i];
        }

        return difference == 0;
    }
}