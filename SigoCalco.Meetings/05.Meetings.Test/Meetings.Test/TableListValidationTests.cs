using System.Text.Json;
using Meetings.Application.Services;
using Meetings.Domain.Exceptions;

namespace Meetings.Test;

public sealed class TableListValidationTests
{
    internal static JsonElement Json(string json) => JsonSerializer.Deserialize<JsonElement>(json);
    internal static JsonElement TableConfig => Json("""{"columns":[{"key":"actividad","label":"Actividad"},{"key":"responsable","label":"Responsable"}]}""");
    private readonly SectionJsonValidator validator = new([new TableSectionValidator(), new ListSectionValidator()]);

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"columns\":[]}")]
    [InlineData("{\"columns\":{}}")]
    [InlineData("{\"columns\":[null]}")]
    [InlineData("{\"columns\":[{\"key\":\"1key\",\"label\":\"A\"}]}")]
    [InlineData("{\"columns\":[{\"key\":\"a b\",\"label\":\"A\"}]}")]
    [InlineData("{\"columns\":[{\"key\":\"a\\n\",\"label\":\"A\"}]}")]
    [InlineData("{\"columns\":[{\"key\":\"a\",\"label\":\" \"}]}")]
    [InlineData("{\"columns\":[{\"key\":\"a\",\"label\":4}]}")]
    [InlineData("{\"columns\":[{\"key\":\"a\",\"label\":\"A\",\"type\":\"date\"}]}")]
    [InlineData("{\"columns\":[{\"key\":\"a\",\"label\":\"A\"},{\"key\":\"a\",\"label\":\"B\"}]}")]
    [InlineData("{\"columns\":[{\"key\":\"a\",\"key\":\"b\",\"label\":\"A\"}]}")]
    [InlineData("{\"columns\":[{\"key\":\"a\",\"label\":\"A\"}],\"extra\":true}")]
    public void Rejects_invalid_table_configuration(string config) =>
        BadRequest(() => validator.ValidateConfiguration("TABLA", Json(config)));

    [Fact]
    public void Enforces_column_key_label_and_JSON_limits()
    {
        JsonElement Columns(int count, int keyLength = 2, int labelLength = 200) => JsonSerializer.SerializeToElement(new
        {
            columns = Enumerable.Range(0, count).Select(i => new { key = "c" + i.ToString().PadLeft(keyLength - 1, 'x'), label = new string('L', labelLength) })
        });
        validator.ValidateConfiguration("TABLA", Columns(100));
        validator.ValidateConfiguration("TABLA", Columns(1, 64));
        BadRequest(() => validator.ValidateConfiguration("TABLA", Columns(101)));
        BadRequest(() => validator.ValidateConfiguration("TABLA", Columns(1, 65)));
        BadRequest(() => validator.ValidateConfiguration("TABLA", Columns(1, 2, 201)));
        foreach (var type in new[] { "TABLA", "LISTA" })
        {
            var config = type == "TABLA" ? TableConfig : Json("""{"mode":"BULLET"}""");
            BadRequest(() => validator.ValidateContent(type, config, JsonSerializer.SerializeToElement(new string('x', 65536)), false));
        }
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[null]")]
    [InlineData("[[]]")]
    [InlineData("[{\"actividad\":\"A\"}]")]
    [InlineData("[{\"actividad\":\"A\",\"responsable\":null}]")]
    [InlineData("[{\"actividad\":5,\"responsable\":\"B\"}]")]
    [InlineData("[{\"actividad\":true,\"responsable\":\"B\"}]")]
    [InlineData("[{\"actividad\":{},\"responsable\":\"B\"}]")]
    [InlineData("[{\"actividad\":\"A\",\"responsable\":\"B\",\"extra\":\"C\"}]")]
    [InlineData("[{\"Actividad\":\"A\",\"responsable\":\"B\"}]")]
    [InlineData("[{\"actividad\":\"A\",\"actividad\":\"B\",\"responsable\":\"C\"}]")]
    [InlineData("[{\"actividad\":\" \",\"responsable\":\"\\t\"}]")]
    public void Rejects_invalid_rows_even_when_optional(string content) =>
        BadRequest(() => validator.ValidateContent("TABLA", TableConfig, Json(content), false));

    [Theory]
    [InlineData("{}")] [InlineData("[]")] [InlineData("{\"mode\":null}")]
    [InlineData("{\"mode\":1}")] [InlineData("{\"mode\":\"bullet\"}")]
    [InlineData("{\"mode\":\"UNKNOWN\"}")] [InlineData("{\"mode\":\"BULLET\",\"extra\":1}")]
    [InlineData("{\"mode\":\"BULLET\",\"mode\":\"NUMBERED\"}")]
    public void Rejects_invalid_list_configuration(string config) =>
        BadRequest(() => validator.ValidateConfiguration("LISTA", Json(config)));

    [Theory]
    [InlineData("{}")] [InlineData("\"one\"")] [InlineData("[null]")] [InlineData("[1]")]
    [InlineData("[true]")] [InlineData("[{}]")] [InlineData("[[]]")] [InlineData("[\"\"]")]
    [InlineData("[\" \"]")] [InlineData("[\"Valid\",\"\\t\"]")]
    public void Rejects_invalid_list_elements_even_when_optional(string content) =>
        BadRequest(() => validator.ValidateContent("LISTA", Json("""{"mode":"BULLET"}"""), Json(content), false));

    [Theory]
    [InlineData("TABLA")] [InlineData("LISTA")]
    public void Preserves_required_optional_and_legacy_null_semantics(string type)
    {
        var config = type == "TABLA" ? TableConfig : Json("""{"mode":"NUMBERED"}""");
        foreach (var empty in new JsonElement?[] { null, Json("null"), Json("[]") })
        {
            validator.ValidateContent(type, config, empty, false);
            BadRequest(() => validator.ValidateContent(type, config, empty, true));
        }
        foreach (var legacy in new JsonElement?[] { null, Json("null") })
        {
            validator.ValidateConfiguration(type, legacy);
            validator.ValidateContent(type, legacy, null, false);
            validator.ValidateContent(type, legacy, Json("null"), false);
            BadRequest(() => validator.ValidateContent(type, legacy, null, true));
            BadRequest(() => validator.ValidateContent(type, legacy, Json("[]"), false));
        }
    }

    [Theory]
    [InlineData("BULLET")] [InlineData("NUMBERED")]
    public void Retains_list_order_spaces_and_duplicate_text(string mode)
    {
        var content = Json("""["  Primero  ","Segundo","  Primero  "]""");
        var result = validator.ResolveContent("LISTA", JsonSerializer.SerializeToElement(new { mode }), content, true);
        Assert.Equal(content.GetRawText(), result!.Value.GetRawText());
    }

    [Fact]
    public void Retains_table_order_and_text_and_allows_individual_empty_cells()
    {
        var content = Json("""[{"actividad":"  Primera  ","responsable":""},{"actividad":"Segunda","responsable":"Tecnología"}]""");
        var result = validator.ResolveContent("TABLA", TableConfig, content, true);
        Assert.Equal(content.GetRawText(), result!.Value.GetRawText());
    }

    private static void BadRequest(Action action) => Assert.Equal(400, Assert.Throws<MeetingsRequestException>(action).StatusCode);
}
