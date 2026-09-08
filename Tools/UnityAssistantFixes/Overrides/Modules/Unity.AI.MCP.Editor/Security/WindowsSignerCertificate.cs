#if UNITY_EDITOR_WIN
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Unity.AI.MCP.Editor.Security
{
    /// <summary>Reads the actual embedded signer's certificate; this does not grant trust.</summary>
    static class WindowsSignerCertificate
    {
        const uint FileObject = 1;
        const uint SignedEmbeddedContent = 1 << 10;
        const uint BinaryFormat = 1 << 1;
        const uint SignerCertificateInfo = 7;
        const uint FindSubjectCertificate = 11 << 16;
        const int NoMatch = unchecked((int)0x80092009);

        public static X509Certificate2 Read(string path)
        {
            IntPtr store = IntPtr.Zero, message = IntPtr.Zero;
            IntPtr signerInfo = IntPtr.Zero, certificate = IntPtr.Zero;
            try
            {
                if (!CryptQueryObject(FileObject, path, SignedEmbeddedContent, BinaryFormat, 0,
                    out uint encoding, out _, out _, out store, out message, IntPtr.Zero))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == NoMatch)
                        return null; // No embedded signature. Existing hash/approval policy still applies.
                    throw new Win32Exception(error);
                }

                uint size = 0;
                if (!CryptMsgGetParam(message, SignerCertificateInfo, 0, IntPtr.Zero, ref size))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                signerInfo = Marshal.AllocHGlobal(checked((int)size));
                if (!CryptMsgGetParam(message, SignerCertificateInfo, 0, signerInfo, ref size))
                    throw new Win32Exception(Marshal.GetLastWin32Error());

                // Match issuer and serial number to the signer, not an arbitrary chain certificate.
                certificate = CertFindCertificateInStore(store, encoding, 0,
                    FindSubjectCertificate, signerInfo, IntPtr.Zero);
                if (certificate == IntPtr.Zero)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                var context = Marshal.PtrToStructure<CertificateContext>(certificate);
                var encoded = new byte[checked((int)context.EncodedLength)];
                Marshal.Copy(context.Encoded, encoded, 0, encoded.Length);
                return new X509Certificate2(encoded);
            }
            finally
            {
                if (certificate != IntPtr.Zero) CertFreeCertificateContext(certificate);
                if (signerInfo != IntPtr.Zero) Marshal.FreeHGlobal(signerInfo);
                if (message != IntPtr.Zero) CryptMsgClose(message);
                if (store != IntPtr.Zero) CertCloseStore(store, 0);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CertificateContext
        {
            public uint Encoding;
            public IntPtr Encoded;
            public uint EncodedLength;
            public IntPtr Info;
            public IntPtr Store;
        }

        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CryptQueryObject(uint type, string file, uint content, uint format,
            uint flags, out uint encoding, out uint contentType, out uint formatType,
            out IntPtr store, out IntPtr message, IntPtr context);

        [DllImport("crypt32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CryptMsgGetParam(IntPtr message, uint parameter, uint index,
            IntPtr data, ref uint size);

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern IntPtr CertFindCertificateInStore(IntPtr store, uint encoding,
            uint flags, uint findType, IntPtr findParameters, IntPtr previous);

        [DllImport("crypt32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CertFreeCertificateContext(IntPtr certificate);

        [DllImport("crypt32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CryptMsgClose(IntPtr message);

        [DllImport("crypt32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CertCloseStore(IntPtr store, uint flags);
    }
}
#endif
