// Access to a live Geo SCADA Expert system through ClearScada.Client.dll.
//
// The client is not referenced at build time: ClearScadaClient loads it on demand and reaches its
// API through reflection (see ClearScadaClient.cs). Only two calls are actually needed:
//   IObjectConfiguration.GetDocumentContent(id, null, stream)   -> MemoryStream in
//   IObjectConfiguration.SetDocumentContent(id, class, stream, version, true, out warnings)
// and both are wrapped here so that the rest of the application never sees a late-bound call.
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace ViewXFileDocTools
{
    /// <summary>A connected system that can read and write mimic document content.</summary>
    internal sealed class ScadaConnection : IDisposable
    {
        private readonly ClearScadaClient _client;
        private readonly object _connection;
        private readonly object _server;
        private readonly string _serverName;

        public ScadaConnection(string serverName)
        {
            _serverName = serverName;
            _client = ClearScadaClient.Load();
            _connection = _client.CreateConnection("CMimic");
            _client.Connect(_connection, serverName, null, null);
            _server = _client.Server(_connection);

            if (!_client.IsLoggedOn(_connection)) TryProvisionalLogon();

            Console.WriteLine("client      : " + _client.AssemblyPath + " (v" + _client.Version + ")");
            Console.WriteLine("connected   : " + _client.IsConnected(_connection) +
                              "  loggedOn=" + _client.IsLoggedOn(_connection) +
                              "  user=" + _client.UserName(_connection));
        }

        /// <summary>
        /// Geo SCADA maps the current Windows account to a SCADA user through the server's
        /// "provisional logon" entry point, which the simple Connection does not expose.
        /// </summary>
        private void TryProvisionalLogon()
        {
            MethodInfo target = FindProvisionalLogon(_server.GetType());
            if (target == null)
            {
                Console.WriteLine("provisional logon: not offered by this client");
                return;
            }

            object[] arguments = target.GetParameters().Length == 2
                ? new object[] { Environment.UserName, new System.Security.SecureString() }
                : new object[] { Environment.UserName };
            try
            {
                target.Invoke(_server, arguments);
            }
            catch (TargetInvocationException e)
            {
                Console.WriteLine("provisional logon failed: " + (e.InnerException ?? e).Message);
            }
        }

        private static MethodInfo FindProvisionalLogon(Type type)
        {
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            foreach (MethodInfo method in type.GetMethods(Flags))
                if (method.Name.IndexOf("LogOnProvisionalUser", StringComparison.Ordinal) >= 0) return method;
            foreach (Type contract in type.GetInterfaces())
                foreach (MethodInfo method in contract.GetMethods(Flags))
                    if (method.Name.IndexOf("LogOnProvisionalUser", StringComparison.Ordinal) >= 0) return method;
            return null;
        }

        public bool IsLoggedOn => _client.IsLoggedOn(_connection);

        public string UserName => _client.UserName(_connection);

        /// <summary>Reads the document content of a CMimic; the bytes are what ScxStorage consumes.</summary>
        public byte[] GetDocumentContent(string path)
        {
            object id = GetObjectId(path);
            return _client.GetDocumentContent(_server, id);
        }

        /// <summary>Writes document content back, keeping the stored configuration version.</summary>
        public void SetDocumentContent(string path, byte[] content)
        {
            object id = GetObjectId(path);
            DocumentInfo before = _client.GetDocumentInfo(_server, id);
            int warnings;
            DocumentInfo after = _client.SetDocumentContent(_server, id, content, before, out warnings);
            Console.WriteLine("stored      : " + after + "  warnings=" + warnings);
        }

        private object GetObjectId(string path)
        {
            object dbObject = _client.GetObject(_connection, path);
            if (dbObject == null) throw new InvalidOperationException("object '" + path + "' was not found on " + _serverName);
            return ClearScadaClient.GetProperty(dbObject, "Id");
        }

        public void Dispose()
        {
            _client.Disconnect(_connection);
        }
    }
}
