using SharpYaml;
using SharpYaml.Serialization;

namespace OpenKnowledgeFormat.Serialization;

/// <summary>
/// Implements OKF v0.3 §11.2 rule 2: where a field is a list (<c>tags</c>, <c>sources</c>, <c>verified</c>,
/// <c>parameters</c>, <c>receipt</c>), a single scalar or mapping is accepted as a one-element list,
/// and scalar strings are never split on commas.
/// </summary>
internal sealed class SingleOrListYamlConverter<TItem> : YamlConverter<List<TItem>>
{
    public override List<TItem>? Read(YamlReader reader)
    {
        switch (reader.TokenType)
        {
            case YamlTokenType.None:
                reader.Read();
                return Read(reader);

            case YamlTokenType.Scalar:
            {
                if (reader.ScalarStyle == ScalarStyle.Plain
                    && reader.ScalarValue is null or "" or "~" or "null" or "Null" or "NULL")
                {
                    reader.Read();
                    return null;
                }

                var item = ReadItem(reader);
                return item is null ? [] : [item];
            }

            case YamlTokenType.StartMapping:
            {
                var item = ReadItem(reader);
                return item is null ? [] : [item];
            }

            case YamlTokenType.StartSequence:
            {
                var list = new List<TItem>();
                reader.Read(); // consume StartSequence
                while (reader.TokenType != YamlTokenType.EndSequence && reader.TokenType != YamlTokenType.None)
                {
                    var item = ReadItem(reader);
                    if (item is not null)
                    {
                        list.Add(item);
                    }
                }

                if (reader.TokenType == YamlTokenType.EndSequence)
                {
                    reader.Read(); // consume EndSequence
                }

                return list;
            }

            default:
                reader.Skip();
                return null;
        }
    }

    public override void Write(YamlWriter writer, List<TItem> value)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        var converter = (YamlConverter<TItem>)writer.GetConverter(typeof(TItem));
        writer.WriteStartSequence();
        foreach (var item in value)
        {
            if (item is null)
            {
                writer.WriteNullValue();
            }
            else
            {
                converter.Write(writer, item);
            }
        }

        writer.WriteEndSequence();
    }

    private static TItem? ReadItem(YamlReader reader)
    {
        var converter = (YamlConverter<TItem>)reader.GetConverter(typeof(TItem));
        return converter.Read(reader);
    }
}
