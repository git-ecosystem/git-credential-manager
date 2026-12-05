using System.Collections.Generic;
using System.Text;

namespace GitCredentialManager.Authentication
{
    public interface IStructuredSecret
    {
        public static class Property
        {
            public const string PasswordExpiry = "password_expiry_utc";
            public const string PasswordExpiryAlternative = "git:password_expiry_utc";
            public const string Provider = "gcm:provider";
            public const string Secret = "password";
            public const string SecretAlternative = "credential";

            public static bool IsSecret(string key)
            {
                return Secret.Equals(key)
                    || SecretAlternative.Equals(key);
            }
            public static bool IsExpiry(string key)
            {
                return PasswordExpiry.Equals(key)
                    || PasswordExpiryAlternative.Equals(key);
            }
        }

        long? Expiry { get; }

        string Provider { get; }

        string Type { get; }

        string Value { get; }

        interface IReadable : IStructuredSecret
        {
            IReadOnlyDictionary<string, string> Properties { get; }

            string GetProperty(string key);
        }

        interface IWritable : IStructuredSecret
        {
            bool SetProperty(string key, string val);
        }

        interface IStorabel : IStructuredSecret
        {
            string Raw { get; }
        }

        interface IMutable : IReadable, IWritable, IStorabel
        {
            string this[string key] {
                get => GetProperty(key);
                set => SetProperty(key, value);
            }
        }

        public class Jwt : StructuredSecret
        {
            protected Jwt(string secret, long? expiry) : base(secret)
            {
                _expiry = expiry;
            }

            private long? _expiry;

            override public long? Expiry => _expiry;

            override public string Type => JsonWebToken.Type;

            override public bool SetProperty(string key, string val)
            {
                // reject expiry override
                if (Property.IsExpiry(key))
                    return false;

                return base.SetProperty(key, val);
            }

            override public bool SetSecret(string val)
            {
                if (!JsonWebToken.TryCreate(val, out JsonWebToken jwt))
                    return false;

                if (!base.SetSecret(val))
                    return false;

                _expiry = jwt.Expiry;
                return true;
            }

            public static bool TryCreate(string raw, out Jwt jwt)
            {
                if (JsonWebToken.TryCreate(raw, out JsonWebToken token))
                {
                    jwt = new Jwt(raw, token.Expiry);
                    return true;
                }
                jwt = null;
                return false;
            }
        }

        static bool TryCreate(string raw, out IStructuredSecret secret)
        {
            if (TryCreate(raw, out IMutable s))
            {
                secret = s;
                return true;
            }
            secret = null;
            return false;
        }

        static bool TryCreate(string raw, out IMutable secret)
        {
            var lines = raw.Split('\n');

            // consider first line of credential blob a "regular" secret
            string password = lines[0];
            if (lines.Length > 1 && password.Length > 0 && password[^1] == '\r')
                password = password[..^1];

            // JsonWebTokens provide expiry as inline data
            if (Jwt.TryCreate(password, out Jwt jwt))
            {
                secret = jwt;
            }
            else if (lines.Length > 1)
            {
                secret = new StructuredSecret(password);
            }
            else
            {
                secret = null;
                return false;
            }

            // set token properties in remaining lines
            for (var i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.Length <= 0)
                    break;
                if (line[^1] == '\r')
                    line = line[..^1];
                var pos = line.IndexOf('=');
                if (pos >= 0)
                    secret.SetProperty(line[0..pos], line[(pos + 1)..]);
            }
            return true;
        }
    }
    public class StructuredSecret(string secret) : IStructuredSecret.IMutable
    {
        private string _secret = secret;
        private readonly Dictionary<string, string> _properties = [];
        private IReadOnlyDictionary<string, string> _propertiesView;

        virtual public long? Expiry {
            get
            {
                // get property value for expiry
                var val = GetProperty(IStructuredSecret.Property.PasswordExpiry)
                    ?? GetProperty(IStructuredSecret.Property.PasswordExpiryAlternative);

                // treat invalid epoch values as unset expiry
                return (val != null && long.TryParse(val, out var e) && e > 0) ? e : null;
            }
        }

        public string Provider
        {
            get => GetProperty(IStructuredSecret.Property.Provider);
            set => SetProperty(IStructuredSecret.Property.Provider, value);
        }

        virtual public string Type => "multiline";

        public string Value
        {
            get => _secret;
            set => SetSecret(value);
        }

        public IReadOnlyDictionary<string, string> Properties => _propertiesView ??= _properties.AsReadOnly();

        virtual public string GetProperty(string key)
        {
            return _properties.TryGetValue(key, out string val) ? val : null;
        }
        virtual public bool SetProperty(string key, string val)
        {
            // reject keys with invalid characters
            if (key == null
                || val.Contains('\0')
                || val.Contains('\n')
                || val.Contains('='))
                return false;

            // special handling of reserved properties
            if (IStructuredSecret.Property.IsSecret(key))
                return SetSecret(val);

            if (val == null)
                return _properties.Remove(key);

            // reject values with invalid characters
            if (val.Contains('\0')
                || val.Contains('\n'))
                return false;

            _properties[key] = val;
            return true;
        }
        virtual public bool SetSecret(string val)
        {
            if (val == null
                || val.Contains('\0')
                || val.Contains('\n'))
                return false;
            _secret = val;
            return true;
        }

        public string Raw
        {
            get
            {
                var s = new StringBuilder(_secret);
                foreach (var e in Properties)
                {
                    s.Append('\n').Append(e.Key).Append('=').Append(e.Value);
                }
                return s.ToString();
            }
        }
    }
}
