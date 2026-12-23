using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AstaPSLauncher.Services
{
    public static class JsonHelper
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer;
        }

        public static string SerializePretty<T>(T obj)
        {
            string raw = CreateSerializer().Serialize(obj);
            return FormatJson(raw);
        }

        public static T Deserialize<T>(string json) where T : new()
        {
            if (string.IsNullOrWhiteSpace(json))
                return new T();
            T result = CreateSerializer().Deserialize<T>(json);
            return result != null ? result : new T();
        }

        public static T LoadFromFile<T>(string path) where T : new()
        {
            try
            {
                if (!File.Exists(path))
                    return new T();
                string content = File.ReadAllText(path, Encoding.UTF8);
                return Deserialize<T>(content);
            }
            catch
            {
                return new T();
            }
        }

        public static void SaveToFileAtomic<T>(string path, T obj)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = SerializePretty(obj);
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Copy(tempPath, path, true);
                File.Delete(tempPath);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }

        private static string FormatJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return json;
            StringBuilder sb = new StringBuilder(json.Length * 2);
            int indent = 0;
            bool inQuotes = false;
            bool escaped = false;

            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (escaped)
                {
                    sb.Append(c);
                    escaped = false;
                    continue;
                }
                if (c == '\\' && inQuotes)
                {
                    sb.Append(c);
                    escaped = true;
                    continue;
                }
                if (c == '"')
                {
                    inQuotes = !inQuotes;
                    sb.Append(c);
                    continue;
                }
                if (!inQuotes)
                {
                    if (c == '{' || c == '[')
                    {
                        sb.Append(c);
                        sb.AppendLine();
                        indent++;
                        AppendIndent(sb, indent);
                    }
                    else if (c == '}' || c == ']')
                    {
                        sb.AppendLine();
                        indent = Math.Max(0, indent - 1);
                        AppendIndent(sb, indent);
                        sb.Append(c);
                    }
                    else if (c == ',')
                    {
                        sb.Append(c);
                        sb.AppendLine();
                        AppendIndent(sb, indent);
                    }
                    else if (c == ':')
                    {
                        sb.Append(": ");
                    }
                    else if (!char.IsWhiteSpace(c))
                    {
                        sb.Append(c);
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static void AppendIndent(StringBuilder sb, int indent)
        {
            for (int i = 0; i < indent; i++)
                sb.Append("  ");
        }
    }
}
