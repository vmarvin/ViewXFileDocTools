// The application root of the ViewX object model: Serck.ViewXApplication, its document
// collections and the entry points that bind a loaded mimic document to the object model.
//
// This is a managed re-implementation of the "Serck Controls ViewX Object Library" automation
// server. Names, interfaces and dispatch ids come from Generated/*.g.cs, which is produced from
// the real type library, so code written against the COM interop compiles against this library
// with only the syntax adjustments listed in ViewXApp/README.md.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ScxStorage.Storage;

namespace Serck
{
    /// <summary>Thrown by a member that the managed object model does not implement.</summary>
    public sealed class ViewXNotSupportedException : NotSupportedException
    {
        public ViewXNotSupportedException(string member)
            : base("ViewXApp: " + member + " is not implemented by this build")
        {
            Member = member;
        }

        public readonly string Member;
    }

    /// <summary>State shared by every adapter of one application instance.</summary>
    internal sealed class ViewXContext
    {
        private readonly Dictionary<object, object> _adapters =
            new Dictionary<object, object>(ReferenceComparer.Instance);

        public ApplicationClass Application { get; internal set; }

        /// <summary>Returns the single adapter of a model object, so identity behaves like COM.</summary>
        public T Wrap<T>(object model, Func<T> create) where T : class
        {
            object existing;
            if (model != null && _adapters.TryGetValue(model, out existing)) return (T)existing;
            T adapter = create();
            if (model != null) _adapters[model] = adapter;
            return adapter;
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public new bool Equals(object x, object y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }

    /// <summary>Entry points that are not part of the COM surface.</summary>
    public static class ViewXApplication
    {
        /// <summary>Creates an empty application (no document attached).</summary>
        public static ApplicationClass Create()
        {
            var application = new ApplicationClass();
            application.Initialize();
            return application;
        }

        /// <summary>Creates an application with one document opened from a mimic file.</summary>
        public static ApplicationClass Open(MimicFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            ApplicationClass application = Create();
            application.FileDocs.OpenDocument(file, null);
            return application;
        }

        /// <summary>Creates an application from the content stream of a live server document.</summary>
        public static ApplicationClass Open(MimicContentStream content, string fullName)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            ApplicationClass application = Create();
            application.FileDocs.OpenDocument(MimicFile.FromContent(content), fullName);
            return application;
        }
    }

    /// <summary>
    /// Serck.ViewXApplication - the automation root. "Serck.ViewXApplication" is the programmatic
    /// identifier the COM library registers for this class.
    /// </summary>
    [Guid("EEAD1002-0777-11D2-AF05-0000E82E7A14")]
    [ProgId("Serck.ViewXApplication")]
    [ClassInterface(ClassInterfaceType.None)]
    public partial class ApplicationClass : Application
    {
        private readonly ViewXContext _context = new ViewXContext();
        private FileDocsClass _documents;

        internal void Initialize()
        {
            _context.Application = this;
        }

        internal ViewXContext Context => _context;

        internal FileDocsClass Documents => _documents ?? (_documents = new FileDocsClass(_context));

        internal FileDocsClass ViewXDocs => Documents;

        internal FileDocsClass FileDocs => Documents;

        public Application Parent => this;

        public Application Application => this;

        public bool Visible { get; set; } = true;

        public ServerDocs get_Documents(string Type) => Documents;

        public FileDocs Mimics => Documents;

        public FileDocs Graphs => Documents;

        public ViewXDocs Lists => Documents;

        public ViewXDocs AlarmLists => Documents;

        public void Logon(string System, string User, string Password)
        {
            throw new ViewXNotSupportedException("IViewXApp.Logon (the library reads files and memory, not systems)");
        }

        public void Logoff(string System)
        {
            // Nothing to do: the library never connects to a system.
        }

        public AlarmBanner AlarmBanner => throw new ViewXNotSupportedException("IViewXApp.AlarmBanner");

        public void VerifyDataSource(string System, out string pError)
        {
            pError = "the managed ViewXApp library reads documents from memory or files, not from a system";
        }

        public bool get_IsSystemConnected(string System) => false;

        public WndState WindowState { get; set; } = WndState.WndNormal;

        public IViewXDoc get_OpenURL(string url, out string pError)
        {
            pError = "URL opening is not implemented";
            return null;
        }

        public override string ToString() => "Serck.ViewXApplication";
    }

    /// <summary>The open document collection (IViewXDocs / IServerDocs / IFileDocs).</summary>
    public class ViewXDocsClass : ViewXDocs
    {
        internal readonly ViewXContext Context;
        internal readonly List<object> Documents = new List<object>();

        internal ViewXDocsClass(ViewXContext context)
        {
            Context = context;
        }

        public Application Parent => Context.Application;

        public Application Application => Context.Application;

        public IEnumerator GetEnumerator() => Documents.GetEnumerator();

        public object this[object Idx]
        {
            get
            {
                int index = Convert.ToInt32(Idx, System.Globalization.CultureInfo.InvariantCulture);
                if (index < 0 || index >= Documents.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "document index " + index + " is out of range");
                return Documents[index];
            }
        }

        public int Count => Documents.Count;

        public virtual void Close() => Documents.Clear();

        internal void OpenDocument(MimicFile file, string fullName)
        {
            var document = new MimicClass(Context, file, fullName);
            Documents.Add(document);
        }

        public override string ToString() => "ViewXDocs(" + Documents.Count + ")";
    }

    /// <summary>The file document collection (IFileDocs).</summary>
    public class FileDocsClass : ViewXDocsClass, FileDocs, ServerDocs
    {
        internal FileDocsClass(ViewXContext context) : base(context)
        {
        }

        public ServerDoc OpenFromServer(bool ReadOnly, string Server, string Path)
        {
            throw new ViewXNotSupportedException(
                "IFileDocs.OpenFromServer (bind a content stream with ViewXApplication.Open instead)");
        }

        public FileDoc Add()
        {
            throw new ViewXNotSupportedException("IFileDocs.Add (creating a document from scratch)");
        }

        public FileDoc Open(string FileName)
        {
            MimicFile file = MimicFile.Open(FileName);
            var document = new MimicClass(Context, file, null);
            Documents.Add(document);
            return document;
        }
    }

    /// <summary>The server document collection (IServerDocs).</summary>
    public class ServerDocsClass : ViewXDocsClass, ServerDocs
    {
        internal ServerDocsClass(ViewXContext context) : base(context)
        {
        }

        public ServerDoc OpenFromServer(bool ReadOnly, string Server, string Path)
        {
            throw new ViewXNotSupportedException(
                "IServerDocs.OpenFromServer (bind a content stream with ViewXApplication.Open instead)");
        }
    }
}



