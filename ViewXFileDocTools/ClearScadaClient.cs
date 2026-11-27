// Late-bound access to the Geo SCADA Expert client (ClearScada.Client.dll).
//
// ViewXFileDocTools has no compile-time reference to that assembly: it is a separately installed, closed
// component whose location differs between machines and whose presence must not be a build
// requirement. Everything the application needs from it - Connection, IObjectConfiguration,
// ObjectDetails, Warning - is reached through reflection, and a missing client is reported as a
// ClearScadaUnavailableException with an actionable message.
//
// The assembly is loaded from (in this order):
//   1. the directory named by the VIEWXFILEDOC_CLIENT_DIR environment variable,
//   2. the default installation directory of the client,
//   3. the directory of the running application (a local copy).
// The directory is also pushed as the native DLL search path, because ClearScada.Client talks to
// native DBClient.dll and friends that live next to it.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ViewXFileDocTools
{
    /// <summary>Thrown when the Geo SCADA client assembly cannot be located or loaded.</summary>
    internal sealed class ClearScadaUnavailableException : Exception
    {
        public ClearScadaUnavailableException(string message, Exception inner = null) : base(message, inner)
        {
        }
    }

    /// <summary>A snapshot of the server's document bookkeeping for one object.</summary>
    internal struct DocumentInfo
    {
        public string ClassName;
        public int ConfigVersion;
        public int ConfigCrc;

        public override string ToString() =>
            "class=" + ClassName + " version=" + ConfigVersion + " crc=" + ConfigCrc;
    }

    /// <summary>Reflection based facade over ClearScada.Client.dll.</summary>
    internal sealed class ClearScadaClient
    {
        public const string AssemblyFileName = "ClearScada.Client.dll";

        public const string DefaultDirectory = @"C:\Program Files\Schneider Electric\ClearSCADA Client";

        private static string _dependencyDirectory;

        private readonly Assembly _assembly;
        private readonly Type _connectionType;
        private readonly Type _objectConfigurationType;

        public string AssemblyPath { get; }

        public Version Version { get; }

        private ClearScadaClient(Assembly assembly, string path)
        {
            _assembly = assembly;
            AssemblyPath = path;
            Version = assembly.GetName().Version;
            _connectionType = RequireType("ClearScada.Client.Simple.Connection");
            _objectConfigurationType = RequireType("ClearScada.Client.Advanced.IObjectConfiguration");
        }

        private Type RequireType(string name)
        {
            Type type = _assembly.GetType(name);
            if (type == null)
                throw new ClearScadaUnavailableException(
                    "the client assembly does not contain " + name + " (version " + Version + ")");
            return type;
        }

        // ---------------------------------------------------------------- loading

        /// <summary>The directory the client is loaded from, or null when it is not installed.</summary>
        public static string ResolveDirectory()
        {
            string configured = Environment.GetEnvironmentVariable("VIEWXFILEDOC_CLIENT_DIR");
            if (!string.IsNullOrEmpty(configured) && File.Exists(Path.Combine(configured, AssemblyFileName)))
                return configured;

            if (File.Exists(Path.Combine(DefaultDirectory, AssemblyFileName))) return DefaultDirectory;

            string local = AppDomain.CurrentDomain.BaseDirectory;
            if (File.Exists(Path.Combine(local, AssemblyFileName))) return local;
            return null;
        }

        public static bool IsAvailable => ResolveDirectory() != null;

        public static ClearScadaClient Load()
        {
            string directory = ResolveDirectory();
            if (directory == null)
                throw new ClearScadaUnavailableException(
                    AssemblyFileName + " was not found. Install the Geo SCADA Expert client, or point " +
                    "the VIEWXFILEDOC_CLIENT_DIR environment variable at the directory that contains it " +
                    "(the usual location is \"" + DefaultDirectory + "\").");

            string path = Path.Combine(directory, AssemblyFileName);
            try
            {
                SetDllDirectory(directory);
                _dependencyDirectory = directory;
                AppDomain.CurrentDomain.AssemblyResolve -= ResolveDependency;
                AppDomain.CurrentDomain.AssemblyResolve += ResolveDependency;
                Assembly assembly = Assembly.LoadFrom(path);
                return new ClearScadaClient(assembly, path);
            }
            catch (Exception e) when (!(e is ClearScadaUnavailableException))
            {
                throw new ClearScadaUnavailableException("cannot load " + path + ": " + e.Message, e);
            }
        }

        /// <summary>Resolves the client's own dependencies (NLog, native wrappers) next to it.</summary>
        private static Assembly ResolveDependency(object sender, ResolveEventArgs args)
        {
            if (_dependencyDirectory == null) return null;
            string name = new AssemblyName(args.Name).Name + ".dll";
            string candidate = Path.Combine(_dependencyDirectory, name);
            return File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string path);

        // ---------------------------------------------------------------- connection

        public object CreateConnection(string clientName)
        {
            try
            {
                return Activator.CreateInstance(_connectionType, clientName);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException ?? e;
            }
        }

        public void Connect(object connection, string server, string user, string password)
        {
            Invoke(connection, "Connect", server);
            if ((bool)GetProperty(connection, "IsLoggedOn")) return;

            // A configured account, when the caller supplied one.
            if (string.IsNullOrEmpty(user)) return;
            Invoke(connection, "LogOn", user, password ?? string.Empty);
        }

        public bool IsLoggedOn(object connection) => (bool)GetProperty(connection, "IsLoggedOn");

        public bool IsConnected(object connection) => (bool)GetProperty(connection, "IsConnected");

        public string UserName(object connection) => (string)GetProperty(connection, "UserName");

        public object Server(object connection) => GetProperty(connection, "Server");

        public object GetObject(object connection, string path) => Invoke(connection, "GetObject", path);

        public void Disconnect(object connection)
        {
            try
            {
                Invoke(connection, "Disconnect");
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("disconnect failed: " + e.Message);
            }
        }

        // ---------------------------------------------------------------- document content

        /// <summary>Calls IObjectConfiguration.GetDocumentContent and returns the copied stream.</summary>
        public byte[] GetDocumentContent(object server, object id)
        {
            using (var memory = new MemoryStream())
            {
                object[] arguments = { id, null, memory };
                InvokeInterface(server, "GetDocumentContent", 3, arguments);
                return memory.ToArray();
            }
        }

        /// <summary>Reads the ObjectDetails of a document without keeping its content.</summary>
        public DocumentInfo GetDocumentInfo(object server, object id)
        {
            using (var memory = new MemoryStream())
            {
                object[] arguments = { id, null, memory };
                object details = InvokeInterface(server, "GetDocumentContent", 3, arguments);
                return ReadDetails(details);
            }
        }

        /// <summary>Writes document content; returns the details the server reports afterwards.</summary>
        public DocumentInfo SetDocumentContent(object server, object id, byte[] content, DocumentInfo expected,
            out int warningCount)
        {
            using (var memory = new MemoryStream(content))
            {
                object[] arguments = { id, expected.ClassName, memory, expected.ConfigVersion, true, null };
                object details = InvokeInterface(server, "SetDocumentContent", 6, arguments);
                var warnings = arguments[5] as Array;
                warningCount = warnings == null ? 0 : warnings.Length;
                if (warnings != null)
                {
                    foreach (object warning in warnings)
                        Console.WriteLine("warning: " + warning);
                }
                return ReadDetails(details);
            }
        }

        private static DocumentInfo ReadDetails(object details)
        {
            if (details == null) return new DocumentInfo();
            Type type = details.GetType();
            return new DocumentInfo
            {
                ClassName = Convert.ToString(GetProperty(details, "ClassName", type)),
                ConfigVersion = Convert.ToInt32(GetProperty(details, "ConfigVersion", type)),
                ConfigCrc = Convert.ToInt32(GetProperty(details, "ConfigCrc", type)),
            };
        }

        // ---------------------------------------------------------------- reflection helpers

        public static object GetProperty(object target, string name) =>
            GetProperty(target, name, target.GetType());

        private static object GetProperty(object target, string name, Type type)
        {
            PropertyInfo property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (property == null)
                throw new MissingMemberException(type.FullName, name);
            return property.GetValue(target, null);
        }

        private static object Invoke(object target, string name, params object[] arguments) =>
            InvokeOn(target, target.GetType(), name, arguments);

        private object InvokeInterface(object target, string name, int parameterCount, object[] arguments)
        {
            return InvokeOn(target, _objectConfigurationType, name, arguments, parameterCount);
        }

        private static object InvokeOn(object target, Type declaring, string name, object[] arguments,
            int parameterCount = -1)
        {
            int count = parameterCount < 0 ? arguments.Length : parameterCount;
            MethodInfo method = FindMethod(declaring, name, count, arguments);
            if (method == null)
                throw new MissingMethodException(declaring.FullName, name + " (" + count + " parameter(s))");
            try
            {
                return method.Invoke(target, arguments);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException ?? e;
            }
        }

        /// <summary>Picks the overload whose parameter types accept the given argument values.</summary>
        private static MethodInfo FindMethod(Type type, string name, int parameterCount, object[] arguments)
        {
            MethodInfo fallback = null;
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (method.Name != name) continue;
                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != parameterCount) continue;
                if (fallback == null) fallback = method;
                if (!Accepts(parameters, arguments)) continue;
                return method;
            }
            return fallback;
        }

        private static bool Accepts(ParameterInfo[] parameters, object[] arguments)
        {
            for (int i = 0; i < parameters.Length; i++)
            {
                object argument = i < arguments.Length ? arguments[i] : null;
                Type parameter = parameters[i].ParameterType;
                if (parameter.IsByRef) parameter = parameter.GetElementType();
                if (argument == null)
                {
                    if (parameter.IsValueType && Nullable.GetUnderlyingType(parameter) == null) return false;
                    continue;
                }
                if (!parameter.IsInstanceOfType(argument)) return false;
            }
            return true;
        }
    }
}
