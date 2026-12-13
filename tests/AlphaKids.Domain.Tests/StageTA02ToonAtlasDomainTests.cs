using System.Globalization;
using System.Text.RegularExpressions;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Pacote TA-02 (Atlas, flipbook e sockets) — contrato do arquivo de regiões: documento JSON (schema v1, fixado por um JSON
/// dourado), validador com cada regra do §3.1 do pacote (uma violação por regra, em pt-BR), regras de nomenclatura/segurança
/// de nomes de arquivo (CWE-22) e a integração com o empacotador.
/// </summary>
public sealed class StageTA02ToonAtlasDomainTests
{
    // ───────────────────────────── JSON dourado ─────────────────────────────

    private const string GoldenJson = """
        {
          "schema_version": 1,
          "context": "toon_lab",
          "variants": [
            {
              "scale": 1,
              "pages": [
                {
                  "file": "toon_lab@1x_0.png",
                  "width": 256,
                  "height": 128
                }
              ]
            }
          ],
          "drawings": [
            {
              "id": "prop_star_coin_00",
              "width": 64,
              "height": 64,
              "pivot_x": 32,
              "pivot_y": 32,
              "sockets": [
                {
                  "name": "glint",
                  "x": 20.5,
                  "y": 14,
                  "rotation": -15.5
                }
              ],
              "rects": [
                {
                  "scale": 1,
                  "page": 0,
                  "x": 3,
                  "y": 3,
                  "width": 64,
                  "height": 64
                }
              ]
            },
            {
              "id": "prop_star_coin_01",
              "width": 64,
              "height": 48,
              "pivot_x": 32,
              "pivot_y": 47.25,
              "sockets": [],
              "rects": [
                {
                  "scale": 1,
                  "page": 0,
                  "x": 73,
                  "y": 3,
                  "width": 64,
                  "height": 48
                }
              ]
            }
          ],
          "clips": [
            {
              "id": "prop_star_coin",
              "fps": 12,
              "loop": "loop",
              "cadence": "effect",
              "frames": [
                "prop_star_coin_00",
                "prop_star_coin_01"
              ]
            },
            {
              "id": "prop_star_coin_bounce",
              "fps": 8,
              "loop": "ping_pong",
              "cadence": "character",
              "frames": [
                "prop_star_coin_00",
                "prop_star_coin_01"
              ]
            },
            {
              "id": "vfx_star_glint",
              "fps": 24,
              "loop": "once",
              "cadence": "effect",
              "frames": [
                "prop_star_coin_00"
              ]
            }
          ]
        }
        """;

    private static ToonAtlasDocument GoldenDocument() => new()
    {
        Context = "toon_lab",
        Variants = [new ToonAtlasVariant { Scale = 1f, Pages = [new ToonAtlasPage { File = "toon_lab@1x_0.png", Width = 256, Height = 128 }] }],
        Drawings =
        [
            new ToonAtlasDrawing
            {
                Id = "prop_star_coin_00",
                Width = 64,
                Height = 64,
                PivotX = 32f,
                PivotY = 32f,
                Sockets = [new ToonAtlasSocket { Name = "glint", X = 20.5f, Y = 14f, Rotation = -15.5f }],
                Rects = [ToonAtlasTestKit.Rect(1f, 0, 3, 3, 64, 64)],
            },
            new ToonAtlasDrawing
            {
                Id = "prop_star_coin_01",
                Width = 64,
                Height = 48,
                PivotX = 32f,
                PivotY = 47.25f,
                Rects = [ToonAtlasTestKit.Rect(1f, 0, 73, 3, 64, 48)],
            },
        ],
        Clips =
        [
            new ToonAtlasClip { Id = "prop_star_coin", Fps = 12, Loop = ToonLoopMode.Loop, Cadence = ToonClipCadence.Effect, Frames = ["prop_star_coin_00", "prop_star_coin_01"] },
            new ToonAtlasClip { Id = "prop_star_coin_bounce", Fps = 8, Loop = ToonLoopMode.PingPong, Cadence = ToonClipCadence.Character, Frames = ["prop_star_coin_00", "prop_star_coin_01"] },
            new ToonAtlasClip { Id = "vfx_star_glint", Fps = 24, Loop = ToonLoopMode.Once, Cadence = ToonClipCadence.Effect, Frames = ["prop_star_coin_00"] },
        ],
    };

    private static string Lf(string text) => text.ReplaceLineEndings("\n");

    [Fact]
    public void Document_GoldenJsonPinsNamesOrderEnumsAndNumberFormat()
    {
        Assert.Equal(Lf(GoldenJson), GoldenDocument().ToJson());
        Assert.Empty(ToonAtlasDocumentValidator.Validate(GoldenDocument(), ToonAtlasStage.Packed));
    }

    [Fact]
    public void Document_GoldenJsonRoundTripsWithoutLoss()
    {
        var parsed = ToonAtlasDocument.Parse(GoldenJson);

        Assert.Equal(ToonAtlasDocument.CurrentSchemaVersion, parsed.SchemaVersion);
        Assert.Equal("toon_lab", parsed.Context);
        Assert.Equal(Lf(GoldenJson), parsed.ToJson());
        Assert.Equal(parsed.ToJson(), ToonAtlasDocument.Parse(parsed.ToJson()).ToJson());

        var coin = parsed.Drawings[0];
        Assert.Equal(64, coin.Width);
        Assert.Equal(20.5f, coin.Sockets[0].X);
        Assert.Equal(-15.5f, coin.Sockets[0].Rotation);
        Assert.Equal(47.25f, parsed.Drawings[1].PivotY);
        Assert.Equal(ToonLoopMode.PingPong, parsed.Clips[1].Loop);
        Assert.Equal(ToonClipCadence.Character, parsed.Clips[1].Cadence);
        Assert.Equal(ToonLoopMode.Once, parsed.Clips[2].Loop);
    }

    [Fact]
    public void Document_JsonUsesLfOnlyAndNoTrailingNewline()
    {
        var json = ToonAtlasTestKit.ValidPacked().ToJson();

        Assert.DoesNotContain('\r', json);
        Assert.False(json.EndsWith('\n'));
        Assert.StartsWith("{\n  \"schema_version\": 1,\n  \"context\": \"toon_lab\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Document_ParseToleratesCommentsAndTrailingCommas()
    {
        const string json = """
            // arquivo de regiões escrito à mão
            {
              "schema_version": 1, /* versão */
              "context": "toon_lab",
              "variants": [],
              "drawings": [
                { "id": "a_00", "width": 8, "height": 8, "pivot_x": 4, "pivot_y": 4, "sockets": [], "rects": [], },
              ],
              "clips": [
                { "id": "a", "fps": 12, "loop": "ping_pong", "cadence": "character", "frames": ["a_00",], },
              ],
            }
            """;

        var doc = ToonAtlasDocument.Parse(json);

        Assert.Single(doc.Drawings);
        Assert.Equal(ToonLoopMode.PingPong, Assert.Single(doc.Clips).Loop);
        Assert.Empty(ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Job));
    }

    [Fact]
    public void Document_MissingOptionalMembersTakeSafeDefaults()
    {
        var doc = ToonAtlasDocument.Parse("{}");

        Assert.Equal(ToonAtlasDocument.CurrentSchemaVersion, doc.SchemaVersion);
        Assert.Equal(string.Empty, doc.Context);
        Assert.Empty(doc.Variants);
        Assert.Empty(doc.Drawings);
        Assert.Empty(doc.Clips);

        var drawing = ToonAtlasDocument.Parse("""{ "drawings": [ { "id": "x" } ] }""").Drawings[0];
        Assert.Empty(drawing.Sockets);
        Assert.Empty(drawing.Rects);
        Assert.Equal(0, drawing.Width);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("\"texto\"")]
    [InlineData("""{ "schema_version": "1" }""")]
    [InlineData("""{ "schema_version": 1.5 }""")]
    [InlineData("""{ "schema_version": 3000000000 }""")]
    [InlineData("""{ "bogus": 1 }""")]
    [InlineData("""{ "Context": "toon_lab" }""")]
    [InlineData("""{ "context": null }""")]
    [InlineData("""{ "drawings": null }""")]
    [InlineData("""{ "drawings": [ { "id": "a", "bogus": 1 } ] }""")]
    [InlineData("""{ "drawings": [ { "id": "a", "rects": [ { "scale": 1, "pagina": 0 } ] } ] }""")]
    [InlineData("""{ "drawings": [ { "id": "a", "width": "64" } ] }""")]
    [InlineData("""{ "drawings": [ { "id": "a", "pivot_x": NaN } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": "sideways" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": 1 } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": "1" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "cadence": 0 } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": "loop, ping_pong" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": "once, loop" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": "LOOP" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": "pingpong" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": " loop" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": "" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "cadence": "character, effect" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "cadence": "Effect" } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "loop": null } ] }""")]
    [InlineData("""{ "clips": [ { "id": "a", "frames": "a_00" } ] }""")]
    public void Document_MalformedJsonIsRejectedAsFormatExceptionInPortuguese(string json)
    {
        var ex = Assert.Throws<FormatException>(() => ToonAtlasDocument.Parse(json));
        Assert.StartsWith("Atlas Toon inválido: ", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Document_NullLiteralAndNullArgumentAreRejected()
    {
        var ex = Assert.Throws<FormatException>(() => ToonAtlasDocument.Parse("null"));
        Assert.Equal("Atlas Toon vazio.", ex.Message);
        Assert.Throws<ArgumentNullException>(() => ToonAtlasDocument.Parse(null!));
    }

    [Fact]
    public void Document_InputAboveTheCharacterLimitIsRejectedBeforeParsing()
    {
        var atLimit = new string(' ', ToonAtlasLimits.MaxJsonCharacters - 2) + "{}";
        Assert.Equal(string.Empty, ToonAtlasDocument.Parse(atLimit).Context);

        var tooLong = new string(' ', ToonAtlasLimits.MaxJsonCharacters) + "{}";
        var ex = Assert.Throws<FormatException>(() => ToonAtlasDocument.Parse(tooLong));
        Assert.Contains("acima do limite", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Document_AbsurdlyDeepJsonIsRejectedAsFormatException()
    {
        Assert.Throws<FormatException>(() => ToonAtlasDocument.Parse(new string('[', 10_000)));
        Assert.Throws<FormatException>(() => ToonAtlasDocument.Parse(string.Concat(Enumerable.Repeat("{\"clips\":[", 40))));
    }

    [Fact]
    public void Document_NumbersBeyondFloatRangeParseAsInfinityAndTheValidatorCatchesThem()
    {
        var doc = ToonAtlasDocument.Parse(
            """
            { "context": "toon_lab", "drawings": [ { "id": "a_00", "width": 8, "height": 8, "pivot_x": 1e999, "pivot_y": 4,
              "sockets": [ { "name": "glint", "x": -1e999, "y": 1, "rotation": 1e999 } ] } ] }
            """);

        Assert.True(float.IsPositiveInfinity(doc.Drawings[0].PivotX));
        var errors = ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Job);
        Assert.Contains(errors, e => e.Contains("pivô", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("posição não finita", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("rotação", StringComparison.Ordinal));
        Assert.Equal(3, errors.Count);
    }

    [Fact]
    public void Document_ToJsonRefusesNonFiniteNumbersAndUndefinedEnums()
    {
        var doc = ToonAtlasTestKit.ValidJob();
        var withNaN = ToonAtlasTestKit.WithDrawing(doc, "prop_star_coin_00", d => d with { PivotX = float.NaN });
        var withInfinity = ToonAtlasTestKit.WithDrawing(doc, "prop_star_coin_00", d => d with { Sockets = [new ToonAtlasSocket { Name = "glint", X = float.PositiveInfinity }] });
        var withUndefinedEnum = ToonAtlasTestKit.WithClip(doc, "prop_star_coin", c => c with { Loop = (ToonLoopMode)99 });

        foreach (var bad in new[] { withNaN, withInfinity, withUndefinedEnum })
        {
            var ex = Assert.Throws<InvalidOperationException>(() => bad.ToJson());
            Assert.Contains("valide o documento", ex.Message, StringComparison.Ordinal);
            Assert.NotNull(ex.InnerException);
        }
    }

    [Fact]
    public void Document_ParsedDocumentThatValidatesAlwaysSerializes()
    {
        // Regressão: "loop, ping_pong" virava o valor indefinido 3; com fps 0 passava no validador e ToJson lançava.
        var parsed = ToonAtlasDocument.Parse(
            """{ "context": "ctx", "clips": [ { "id": "c", "fps": 0, "loop": "ping_pong", "frames": ["a"] } ], "drawings": [ { "id": "a", "width": 1, "height": 1 } ] }""");
        Assert.Empty(ToonAtlasDocumentValidator.Validate(parsed, ToonAtlasStage.Job));
        Assert.Contains("\"loop\": \"ping_pong\"", parsed.ToJson(), StringComparison.Ordinal);

        // E o caminho de mão: valor indefinido com fps 0 não pode passar no validador nem serializar.
        var handBuilt = ToonAtlasTestKit.WithClip(ToonAtlasTestKit.ValidJob(), "vfx_star_glint_set", c => c with { Loop = (ToonLoopMode)3 });
        Assert.NotEmpty(ToonAtlasDocumentValidator.Validate(handBuilt, ToonAtlasStage.Job));
        Assert.Throws<InvalidOperationException>(() => handBuilt.ToJson());
    }

    [Fact]
    public void Document_SerializationAndMessagesIgnoreTheCurrentCulture()
    {
        var doc = ToonAtlasTestKit.ValidPacked();
        var invalid = ToonAtlasTestKit.WithDrawing(
            doc with { SchemaVersion = 2 },
            "prop_star_coin_00",
            d => d with { PivotX = 64.5f, Sockets = [new ToonAtlasSocket { Name = "glint", X = 129.25f, Y = 1f, Rotation = 400.5f }] });

        string[] cultures = ["pt-BR", "de-DE", "fr-FR"];
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var expectedJson = doc.ToJson();
            var expectedMessages = ToonAtlasDocumentValidator.Validate(invalid, ToonAtlasStage.Packed).ToArray();
            Assert.Contains(expectedMessages, m => m.Contains("(64.5; 32)", StringComparison.Ordinal));
            Assert.Contains("\"scale\": 1.5", expectedJson, StringComparison.Ordinal);

            foreach (var name in cultures)
            {
                CultureInfo culture;
                try
                {
                    culture = CultureInfo.GetCultureInfo(name);
                }
                catch (CultureNotFoundException)
                {
                    continue; // globalização invariante: nada a comparar
                }

                CultureInfo.CurrentCulture = culture;
                Assert.Equal(expectedJson, doc.ToJson());
                Assert.Equal(expectedJson, ToonAtlasDocument.Parse(expectedJson).ToJson());
                Assert.Equal(expectedMessages, ToonAtlasDocumentValidator.Validate(invalid, ToonAtlasStage.Packed).ToArray());
                Assert.Equal("1.5", ToonAtlasNaming.ScaleText(1.5f));
                Assert.Equal("toon_lab@1.5x_0.png", ToonAtlasNaming.PageFileName("toon_lab", 1.5f, 0));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Document_HelpersFindDrawingsClipsVariantsAndRects()
    {
        var doc = ToonAtlasTestKit.ValidPacked();

        Assert.True(doc.TryGetDrawing("vfx_star_glint_01", out var drawing));
        Assert.NotNull(drawing);
        Assert.Equal(48, drawing.Width);
        Assert.False(doc.TryGetDrawing("nao_existe", out _));
        Assert.False(doc.TryGetDrawing("PROP_STAR_COIN_00", out _));

        Assert.True(doc.TryGetClip("vfx_star_glint", out var clip));
        Assert.NotNull(clip);
        Assert.Equal(24, clip.Fps);
        Assert.False(doc.TryGetClip("nao_existe", out _));

        Assert.True(doc.TryGetVariant(1.5f, out var variant));
        Assert.NotNull(variant);
        Assert.Equal(1.5f, variant.Scale);
        Assert.False(doc.TryGetVariant(2f, out _));

        Assert.True(doc.TryGetRect(drawing, 1.5f, out var rect));
        Assert.NotNull(rect);
        Assert.Equal(72, rect.Width); // 48 × 1,5
        Assert.Equal(1.5f, rect.Scale);
        Assert.True(drawing.TryGetRect(1f, out var rect1x));
        Assert.NotNull(rect1x);
        Assert.Equal(48, rect1x.Width);
        Assert.False(doc.TryGetRect(drawing, 3f, out _));
        Assert.True(doc.TryGetRect("prop_star_coin_00", 1f, out var byId));
        Assert.NotNull(byId);
        Assert.Equal(64, byId.Height);
        Assert.False(doc.TryGetRect("nao_existe", 1f, out _));
        Assert.Throws<ArgumentNullException>(() => doc.TryGetRect((ToonAtlasDrawing)null!, 1f, out _));

        Assert.False(drawing.TryGetSocket("nenhum", out _));
        Assert.True(doc.TryGetDrawing("prop_star_coin_00", out var withSocket));
        Assert.NotNull(withSocket);
        Assert.True(withSocket.TryGetSocket("glint", out var socket));
        Assert.NotNull(socket);
        Assert.Equal(20.5f, socket.X);
    }

    [Fact]
    public void Document_HelpersTolerateNullListsFromHandBuiltDocuments()
    {
        var hollow = new ToonAtlasDocument { Variants = null!, Drawings = null!, Clips = null! };

        Assert.False(hollow.TryGetDrawing("a", out _));
        Assert.False(hollow.TryGetClip("a", out _));
        Assert.False(hollow.TryGetVariant(1f, out _));
        Assert.False(hollow.TryGetRect("a", 1f, out _));
        Assert.Empty(hollow.GetVariantInfos());
        Assert.False(new ToonAtlasDrawing { Rects = null!, Sockets = null! }.TryGetRect(1f, out _));
        Assert.False(new ToonAtlasDrawing { Rects = null!, Sockets = null! }.TryGetSocket("a", out _));
        Assert.Equal(0L, new ToonAtlasVariant { Pages = null! }.TotalBytes());
    }

    [Fact]
    public void Document_VariantBytesAndInfosFollowThePageGeometry()
    {
        var doc = ToonAtlasTestKit.ValidPacked();
        var infos = doc.GetVariantInfos();

        Assert.Equal([1f, 1.5f], infos.Select(i => i.Scale).ToArray());
        Assert.All(doc.Variants, v => Assert.Equal(v.Pages.Sum(p => (long)p.Width * p.Height * 4), v.TotalBytes()));
        Assert.Equal(doc.Variants.Select(v => v.TotalBytes()).ToArray(), infos.Select(i => i.Bytes).ToArray());

        var huge = new ToonAtlasVariant
        {
            Scale = 1f,
            Pages = Enumerable.Repeat(new ToonAtlasPage { File = "a.png", Width = int.MaxValue, Height = int.MaxValue }, 4).ToList(),
        };
        Assert.Equal(long.MaxValue, huge.TotalBytes());
    }

    // ───────────────────────────── Validador: documentos válidos e etapas ─────────────────────────────

    [Fact]
    public void Validator_ValidJobAndValidPackedPassTheirOwnStage()
    {
        Assert.Empty(ToonAtlasDocumentValidator.Validate(ToonAtlasTestKit.ValidJob(), ToonAtlasStage.Job));
        Assert.Empty(ToonAtlasDocumentValidator.Validate(ToonAtlasTestKit.ValidPacked(), ToonAtlasStage.Packed));
        Assert.Empty(ToonAtlasDocumentValidator.Validate(ToonAtlasTestKit.HandPacked(), ToonAtlasStage.Packed));
        Assert.Empty(ToonAtlasDocumentValidator.Validate(new ToonAtlasDocument { Context = "x" }, ToonAtlasStage.Job));
    }

    [Fact]
    public void Validator_StagesAreNotInterchangeable()
    {
        var packedAsJob = ToonAtlasDocumentValidator.Validate(ToonAtlasTestKit.HandPacked(), ToonAtlasStage.Job);
        Assert.Contains(packedAsJob, e => e.Contains("job: 'variants' deve estar vazio", StringComparison.Ordinal));
        Assert.Equal(3 + 1, packedAsJob.Count); // 3 desenhos com 'rects' + 'variants'

        var jobAsPacked = ToonAtlasDocumentValidator.Validate(ToonAtlasTestKit.ValidJob(), ToonAtlasStage.Packed);
        Assert.Equal("atlas empacotado: 'variants' vazio (a variante 1x é obrigatória).", Assert.Single(jobAsPacked));
    }

    [Fact]
    public void Validator_RejectsNullDocumentAndUndefinedStage()
    {
        Assert.Throws<ArgumentNullException>(() => ToonAtlasDocumentValidator.Validate(null!, ToonAtlasStage.Job));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasDocumentValidator.Validate(new ToonAtlasDocument(), (ToonAtlasStage)7));
    }

    // ───────────────────────────── Validador: regras comuns ─────────────────────────────

    private static void AssertOnly(ToonAtlasDocument doc, ToonAtlasStage stage, string expectedFragment)
    {
        var errors = ToonAtlasDocumentValidator.Validate(doc, stage);
        var message = Assert.Single(errors); // um defeito, uma mensagem (sem cascata)
        Assert.Contains(expectedFragment, message, StringComparison.Ordinal);
    }

    private static void AssertClean(ToonAtlasDocument doc, ToonAtlasStage stage) =>
        Assert.Empty(ToonAtlasDocumentValidator.Validate(doc, stage));

    private static ToonAtlasDocument Job(Func<ToonAtlasDrawing, ToonAtlasDrawing> change) =>
        ToonAtlasTestKit.WithDrawing(ToonAtlasTestKit.ValidJob(), "prop_star_coin_00", change);

    [Fact]
    public void Validator_SchemaVersionMustBeOne()
    {
        var job = ToonAtlasTestKit.ValidJob();
        AssertOnly(job with { SchemaVersion = 2 }, ToonAtlasStage.Job, "schema_version 2 não suportada (esperado 1).");
        AssertOnly(job with { SchemaVersion = 0 }, ToonAtlasStage.Job, "schema_version 0 não suportada");
        AssertOnly(job with { SchemaVersion = -1 }, ToonAtlasStage.Job, "schema_version -1 não suportada");
        AssertClean(job with { SchemaVersion = 1 }, ToonAtlasStage.Job);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ilha1")]
    [InlineData("ilha-1")]
    [InlineData("ilha 1")]
    [InlineData("_ilha")]
    [InlineData("ilha_")]
    [InlineData("ilha__1")]
    [InlineData("ilhá")]
    [InlineData("toon_lab\n")]
    [InlineData("../toon_lab")]
    public void Validator_ContextMustBeSnakeCaseAscii(string context)
    {
        AssertOnly(ToonAtlasTestKit.ValidJob() with { Context = context }, ToonAtlasStage.Job, "fora do padrão snake_case ASCII");
    }

    [Theory]
    [InlineData("a")]
    [InlineData("global_ui")]
    [InlineData("ilha1")]
    [InlineData("lesson_balloons")]
    [InlineData("toon_lab")]
    [InlineData("a1_b2_c3")]
    [InlineData("0")]
    public void Validator_ContextAcceptsTheDocumentedContexts(string context)
    {
        AssertClean(ToonAtlasTestKit.ValidJob() with { Context = context }, ToonAtlasStage.Job);
    }

    [Fact]
    public void Validator_ContextLengthIsBounded()
    {
        var job = ToonAtlasTestKit.ValidJob();
        AssertClean(job with { Context = new string('a', ToonAtlasLimits.MaxIdLength) }, ToonAtlasStage.Job);
        AssertOnly(job with { Context = new string('a', ToonAtlasLimits.MaxIdLength + 1) }, ToonAtlasStage.Job, "fora do padrão");
    }

    // ───────────────────────────── Validador: desenhos ─────────────────────────────

    [Theory]
    [InlineData("Prop_Star")]
    [InlineData("prop star")]
    [InlineData("prop-star")]
    [InlineData("prop__star")]
    [InlineData("_prop")]
    [InlineData("prop_")]
    [InlineData("")]
    [InlineData("moeda_é")]
    public void Validator_DrawingIdMustBeSnakeCaseAscii(string id)
    {
        AssertOnly(Job(d => d with { Id = id }) with { Clips = [] }, ToonAtlasStage.Job, ": ID fora do padrão snake_case ASCII");
    }

    [Fact]
    public void Validator_DrawingIdsMustBeUniqueAndEachDuplicateIsReportedOnce()
    {
        var job = ToonAtlasTestKit.ValidJob();
        var twice = job with { Drawings = [.. job.Drawings, job.Drawings[0]] };
        AssertOnly(twice, ToonAtlasStage.Job, "desenho 'prop_star_coin_00': ID duplicado.");

        var thrice = job with { Drawings = [.. job.Drawings, job.Drawings[0], job.Drawings[0]] };
        AssertOnly(thrice, ToonAtlasStage.Job, "ID duplicado.");
    }

    [Theory]
    [InlineData(0, 64, "largura 0 fora do intervalo 1..2048")]
    [InlineData(-5, 64, "largura -5 fora do intervalo 1..2048")]
    [InlineData(2049, 64, "largura 2049 fora do intervalo 1..2048")]
    [InlineData(64, 0, "altura 0 fora do intervalo 1..2048")]
    [InlineData(64, 2049, "altura 2049 fora do intervalo 1..2048")]
    public void Validator_DrawingSizeMustBeWithinOneAnd2048WithoutCascading(int width, int height, string fragment)
    {
        // Largura/altura inválida também deixaria pivô e sockets "fora", mas essas verificações são puladas: uma mensagem só.
        AssertOnly(Job(d => d with { Width = width, Height = height }), ToonAtlasStage.Job, fragment);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2048, 2048)]
    [InlineData(1, 2048)]
    [InlineData(2048, 1)]
    public void Validator_DrawingSizeBoundariesAreInclusive(int width, int height)
    {
        AssertClean(Job(d => d with { Width = width, Height = height, PivotX = 0, PivotY = 0, Sockets = [] }), ToonAtlasStage.Job);
    }

    [Theory]
    [InlineData(-0.01f, 32f)]
    [InlineData(64.01f, 32f)]
    [InlineData(32f, -0.01f)]
    [InlineData(32f, 64.01f)]
    [InlineData(float.NaN, 32f)]
    [InlineData(32f, float.NaN)]
    [InlineData(float.PositiveInfinity, 32f)]
    [InlineData(32f, float.NegativeInfinity)]
    public void Validator_PivotMustBeInsideTheDrawing(float pivotX, float pivotY)
    {
        AssertOnly(Job(d => d with { PivotX = pivotX, PivotY = pivotY }), ToonAtlasStage.Job, "fora do desenho (0..64 x 0..64)");
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(64f, 64f)]
    [InlineData(0f, 64f)]
    [InlineData(64f, 0f)]
    [InlineData(31.5f, 12.25f)]
    public void Validator_PivotOnTheBorderIsInside(float pivotX, float pivotY)
    {
        AssertClean(Job(d => d with { PivotX = pivotX, PivotY = pivotY }), ToonAtlasStage.Job);
    }

    // ───────────────────────────── Validador: sockets ─────────────────────────────

    private static ToonAtlasDocument WithSockets(params ToonAtlasSocket[] sockets) => Job(d => d with { Sockets = sockets });

    [Theory]
    [InlineData("Glint")]
    [InlineData("1glint")]
    [InlineData("hand2")]
    [InlineData("_hand")]
    [InlineData("hand_")]
    [InlineData("hand__r")]
    [InlineData("hand-r")]
    [InlineData("mão")]
    [InlineData("")]
    public void Validator_SocketNameMustStartWithALetterInSnakeCase(string name)
    {
        AssertOnly(WithSockets(new ToonAtlasSocket { Name = name, X = 1, Y = 1 }), ToonAtlasStage.Job, "fora do padrão snake_case (começa por letra");
    }

    [Theory]
    [InlineData("mouth")]
    [InlineData("hand_r")]
    [InlineData("wing_l2")]
    [InlineData("a")]
    [InlineData("hat_2_b")]
    public void Validator_SocketNamesFromThePipelineAreAccepted(string name)
    {
        AssertClean(WithSockets(new ToonAtlasSocket { Name = name, X = 1, Y = 1 }), ToonAtlasStage.Job);
    }

    [Fact]
    public void Validator_SocketNamesMustBeUniquePerDrawingButMayRepeatAcrossDrawings()
    {
        AssertOnly(
            WithSockets(new ToonAtlasSocket { Name = "glint" }, new ToonAtlasSocket { Name = "glint", X = 5 }, new ToonAtlasSocket { Name = "glint", X = 6 }),
            ToonAtlasStage.Job,
            "socket 'glint' duplicado.");

        // prop_star_coin_00 e prop_star_coin_01 usam "glint" no job válido: o mesmo nome em desenhos diferentes é normal
        AssertClean(ToonAtlasTestKit.ValidJob(), ToonAtlasStage.Job);
    }

    [Theory]
    [InlineData(-64f, -64f)]
    [InlineData(128f, 128f)]
    [InlineData(-64f, 128f)]
    [InlineData(0f, 0f)]
    public void Validator_SocketPositionBoundariesAreInclusive(float x, float y)
    {
        AssertClean(WithSockets(new ToonAtlasSocket { Name = "glint", X = x, Y = y }), ToonAtlasStage.Job);
    }

    [Theory]
    [InlineData(-64.01f, 0f)]
    [InlineData(128.01f, 0f)]
    [InlineData(0f, -64.01f)]
    [InlineData(0f, 128.01f)]
    public void Validator_SocketPositionMustBeWithinMinusSizeAndTwiceSize(float x, float y)
    {
        AssertOnly(WithSockets(new ToonAtlasSocket { Name = "glint", X = x, Y = y }), ToonAtlasStage.Job, "fora de -64..128 x -64..128");
    }

    [Theory]
    [InlineData(float.NaN, 0f)]
    [InlineData(0f, float.NaN)]
    [InlineData(float.PositiveInfinity, 0f)]
    [InlineData(0f, float.NegativeInfinity)]
    public void Validator_SocketPositionMustBeFinite(float x, float y)
    {
        AssertOnly(WithSockets(new ToonAtlasSocket { Name = "glint", X = x, Y = y }), ToonAtlasStage.Job, "posição não finita");
    }

    [Theory]
    [InlineData(-360f)]
    [InlineData(360f)]
    [InlineData(0f)]
    [InlineData(359.99f)]
    public void Validator_SocketRotationWithinMinus360To360IsAccepted(float rotation)
    {
        AssertClean(WithSockets(new ToonAtlasSocket { Name = "glint", Rotation = rotation }), ToonAtlasStage.Job);
    }

    [Fact]
    public void Validator_SocketRotationNegativeZeroIsAccepted()
    {
        // xUnit trata -0f e 0f como dados duplicados; o zero negativo é exercitado aqui.
        Validator_SocketRotationWithinMinus360To360IsAccepted(-0f);
    }

    [Theory]
    [InlineData(-360.01f)]
    [InlineData(360.01f)]
    [InlineData(1e30f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Validator_SocketRotationMustBeFiniteAndWithinMinus360To360(float rotation)
    {
        AssertOnly(WithSockets(new ToonAtlasSocket { Name = "glint", Rotation = rotation }), ToonAtlasStage.Job, "fora de -360..360 (ou não finita)");
    }

    [Fact]
    public void Validator_SocketCountIsBounded()
    {
        var many = Enumerable.Range(0, ToonAtlasLimits.MaxSocketsPerDrawing + 1)
            .Select(i => new ToonAtlasSocket { Name = $"s_{i}", X = 1, Y = 1 })
            .ToArray();

        AssertOnly(WithSockets(many), ToonAtlasStage.Job, "excedem o limite de 32");
        AssertClean(WithSockets(many[..ToonAtlasLimits.MaxSocketsPerDrawing]), ToonAtlasStage.Job);
    }

    // ───────────────────────────── Validador: clipes ─────────────────────────────

    private static ToonAtlasDocument WithCoinClip(Func<ToonAtlasClip, ToonAtlasClip> change) =>
        ToonAtlasTestKit.WithClip(ToonAtlasTestKit.ValidJob(), "prop_star_coin", change);

    [Theory]
    [InlineData("Prop")]
    [InlineData("prop coin")]
    [InlineData("prop-coin")]
    [InlineData("_coin")]
    [InlineData("coin_")]
    [InlineData("")]
    public void Validator_ClipIdMustBeSnakeCaseAscii(string id)
    {
        AssertOnly(WithCoinClip(c => c with { Id = id }), ToonAtlasStage.Job, ": ID fora do padrão snake_case ASCII");
    }

    [Fact]
    public void Validator_ClipIdsMustBeUniqueButMayEqualADrawingId()
    {
        var job = ToonAtlasTestKit.ValidJob();
        AssertOnly(job with { Clips = [.. job.Clips, job.Clips[0]] }, ToonAtlasStage.Job, "clipe 'prop_star_coin': ID duplicado.");

        // clipe e desenho são espaços de nomes distintos: um clipe de 1 desenho pode ter o mesmo ID do desenho
        var oneShot = new ToonAtlasClip { Id = "prop_star_coin_00", Fps = 0, Frames = ["prop_star_coin_00"] };
        AssertClean(job with { Clips = [.. job.Clips, oneShot] }, ToonAtlasStage.Job);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(12)]
    [InlineData(24)]
    public void Validator_ClipFpsAcceptsTheAuthoredCadences(int fps)
    {
        AssertClean(WithCoinClip(c => c with { Fps = fps }), ToonAtlasStage.Job);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(13)]
    [InlineData(25)]
    [InlineData(30)]
    [InlineData(60)]
    public void Validator_ClipFpsOutsideTheAllowedSetIsRejected(int fps)
    {
        AssertOnly(WithCoinClip(c => c with { Fps = fps }), ToonAtlasStage.Job, "fora de {0, 6, 8, 12, 24} (0 = conjunto indexado)");
    }

    [Fact]
    public void Validator_ClipNeedsBetweenOneAnd256Frames()
    {
        AssertOnly(WithCoinClip(c => c with { Frames = [] }), ToonAtlasStage.Job, "deve ter de 1 a 256 desenhos (tem 0)");

        var max = Enumerable.Repeat("prop_star_coin_00", ToonAtlasLimits.MaxFramesPerClip).ToList();
        AssertClean(WithCoinClip(c => c with { Frames = max }), ToonAtlasStage.Job);
        AssertOnly(WithCoinClip(c => c with { Frames = [.. max, "prop_star_coin_00"] }), ToonAtlasStage.Job, "(tem 257)");
        AssertClean(WithCoinClip(c => c with { Frames = ["prop_star_coin_00"] }), ToonAtlasStage.Job);
    }

    [Fact]
    public void Validator_EveryFrameMustReferenceAnExistingDrawingAndEachMissingIdIsReportedOncePerClip()
    {
        AssertOnly(
            WithCoinClip(c => c with { Frames = ["prop_star_coin_00", "fantasma"] }),
            ToonAtlasStage.Job,
            "clipe 'prop_star_coin': desenho 'fantasma' (posição 1) não existe no atlas.");

        AssertOnly(
            WithCoinClip(c => c with { Frames = ["fantasma", "fantasma", "fantasma"] }),
            ToonAtlasStage.Job,
            "desenho 'fantasma' (posição 0)");

        // IDs diferentes continuam sendo mensagens diferentes
        var two = ToonAtlasDocumentValidator.Validate(WithCoinClip(c => c with { Frames = ["a_1", "b_2"] }), ToonAtlasStage.Job);
        Assert.Equal(2, two.Count);

        // a verificação é ordinal e diferencia maiúsculas
        AssertOnly(WithCoinClip(c => c with { Frames = ["PROP_STAR_COIN_00"] }), ToonAtlasStage.Job, "não existe no atlas");
    }

    [Fact]
    public void Validator_NullAndEmptyFrameEntriesAreMissingDrawings()
    {
        AssertOnly(WithCoinClip(c => c with { Frames = ["prop_star_coin_00", null!] }), ToonAtlasStage.Job, "desenho <nulo> (posição 1)");
        AssertOnly(WithCoinClip(c => c with { Frames = [""] }), ToonAtlasStage.Job, "desenho '' (posição 0)");
    }

    [Fact]
    public void Validator_FramesMayRepeatADrawing()
    {
        AssertClean(WithCoinClip(c => c with { Frames = ["prop_star_coin_00", "prop_star_coin_01", "prop_star_coin_00"] }), ToonAtlasStage.Job);
    }

    [Fact]
    public void Validator_LoopAndCadenceMustBeDefinedEvenForIndexedSets()
    {
        // fps 0: o modo de repetição não é usado, mas um valor indefinido quebraria ToJson — então é recusado também.
        AssertOnly(WithCoinClip(c => c with { Fps = 0, Loop = (ToonLoopMode)99 }), ToonAtlasStage.Job, "loop 99 inválido (use once, loop ou ping_pong)");
        AssertOnly(WithCoinClip(c => c with { Fps = 0, Loop = (ToonLoopMode)3 }), ToonAtlasStage.Job, "loop 3 inválido");
        AssertClean(WithCoinClip(c => c with { Fps = 0, Loop = ToonLoopMode.PingPong }), ToonAtlasStage.Job);
        AssertOnly(WithCoinClip(c => c with { Fps = 12, Loop = (ToonLoopMode)99 }), ToonAtlasStage.Job, "loop 99 inválido (use once, loop ou ping_pong)");
        AssertOnly(WithCoinClip(c => c with { Fps = 12, Cadence = (ToonClipCadence)5 }), ToonAtlasStage.Job, "cadence 5 inválida (use character ou effect)");
        AssertOnly(WithCoinClip(c => c with { Fps = 0, Cadence = (ToonClipCadence)5 }), ToonAtlasStage.Job, "cadence 5 inválida");
    }

    // ───────────────────────────── Validador: job ─────────────────────────────

    [Fact]
    public void Validator_JobMustNotCarryVariantsOrRects()
    {
        var job = ToonAtlasTestKit.ValidJob();

        var withVariant = job with { Variants = [new ToonAtlasVariant { Scale = 1f }] };
        AssertOnly(withVariant, ToonAtlasStage.Job, "job: 'variants' deve estar vazio (as variantes só existem no atlas empacotado).");

        var withRect = Job(d => d with { Rects = [ToonAtlasTestKit.Rect(1f, 0, 0, 0, 64, 64)] });
        AssertOnly(withRect, ToonAtlasStage.Job, "desenho 'prop_star_coin_00': job não pode conter 'rects'");

        var both = ToonAtlasDocumentValidator.Validate(withVariant with { Drawings = withRect.Drawings }, ToonAtlasStage.Job);
        Assert.Equal(2, both.Count);
    }

    // ───────────────────────────── Validador: atlas empacotado ─────────────────────────────

    private static ToonAtlasDocument Packed(Func<ToonAtlasDocument, ToonAtlasDocument> change) => change(ToonAtlasTestKit.HandPacked());

    private static ToonAtlasDocument MoveRect(ToonAtlasDocument doc, string drawingId, float scale, Func<ToonAtlasRect, ToonAtlasRect> change) =>
        ToonAtlasTestKit.WithRect(doc, drawingId, scale, change);

    [Fact]
    public void Validator_PackedNeedsVariantsAndTheBaseScale()
    {
        AssertOnly(ToonAtlasTestKit.HandPacked() with { Variants = [] }, ToonAtlasStage.Packed, "'variants' vazio");

        // sem a variante 1x (e sem seus retângulos): só a ausência da 1x é reportada
        var without1x = Packed(doc =>
        {
            var drawings = doc.Drawings.Select(d => d with { Rects = d.Rects.Where(r => r.Scale != 1f).ToList() }).ToList();
            return doc with { Variants = doc.Variants.Where(v => v.Scale != 1f).ToList(), Drawings = drawings };
        });
        AssertOnly(without1x, ToonAtlasStage.Packed, "a variante 1x (720p) é obrigatória");
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(1.25f)]
    [InlineData(4f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Validator_PackedScalesMustBeOneOfTheAtlasScales(float scale)
    {
        var doc = Packed(d => d with { Variants = [.. d.Variants, new ToonAtlasVariant { Scale = scale, Pages = [new ToonAtlasPage { File = "extra.png", Width = 4, Height = 4 }] }] });
        AssertOnly(doc, ToonAtlasStage.Packed, "escala fora de {0,5; 1; 1,5; 2; 3}");
    }

    [Fact]
    public void Validator_PackedScalesMustBeStrictlyAscending()
    {
        var swapped = Packed(d => d with { Variants = [d.Variants[1], d.Variants[0]] });
        AssertOnly(swapped, ToonAtlasStage.Packed, "ordem estritamente crescente");

        // repetição de uma escala (com arquivos distintos): ordem violada, retângulos continuam checados contra a primeira
        var repeated = Packed(d => d with
        {
            Variants = [d.Variants[0], d.Variants[0] with { Pages = [new ToonAtlasPage { File = "copia.png", Width = 256, Height = 256 }] }, d.Variants[1]],
        });
        AssertOnly(repeated, ToonAtlasStage.Packed, "ordem estritamente crescente");
    }

    [Fact]
    public void Validator_PackedAcceptsAllFourScalesAndPartialSetsContainingOne()
    {
        var job = ToonAtlasTestKit.ValidJob();
        AssertClean(ToonAtlasTestKit.PackWithRealPacker(job, 1f, 1.5f, 2f, 3f), ToonAtlasStage.Packed);
        AssertClean(ToonAtlasTestKit.PackWithRealPacker(job, 1f), ToonAtlasStage.Packed);
        AssertClean(ToonAtlasTestKit.PackWithRealPacker(job, 1f, 3f), ToonAtlasStage.Packed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a.txt")]
    [InlineData("a")]
    [InlineData(".png")]
    [InlineData("../a.png")]
    [InlineData("sub/a.png")]
    [InlineData("sub\\a.png")]
    [InlineData("/etc/a.png")]
    [InlineData("C:a.png")]
    [InlineData("C:\\a.png")]
    [InlineData("a:stream.png")]
    [InlineData("a..png")]
    [InlineData("a.png.")]
    [InlineData("a.png ")]
    [InlineData(" a.png")]
    [InlineData("a b.png")]
    [InlineData("ação.png")]
    [InlineData("con.png")]
    [InlineData("NUL.PNG")]
    [InlineData("lpt1.png")]
    [InlineData("a*.png")]
    [InlineData("a?.png")]
    public void Validator_PackedPageFileMustBeAPlainPngFileName(string file)
    {
        var doc = Packed(d => ToonAtlasTestKit.WithVariant(d, 1f, v => v with { Pages = [v.Pages[0] with { File = file }, .. v.Pages.Skip(1)] }));
        AssertOnly(doc, ToonAtlasStage.Packed, "arquivo");
    }

    [Fact]
    public void Validator_PackedPageFileWithControlCharactersIsRejectedAndNeverEchoed()
    {
        foreach (var control in new[] { '\u0000', '\u0001', '\t', '\n', '\r', '\u001b', '\u007f', '\u0085', '\u2028', '\u2029', '\u202e', '\ufeff' })
        {
            var file = $"a{control}b.png";
            var doc = Packed(d => ToonAtlasTestKit.WithVariant(d, 1f, v => v with { Pages = [v.Pages[0] with { File = file }] }));
            var message = Assert.Single(ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Packed));

            Assert.Contains("inválido", message, StringComparison.Ordinal);
            Assert.DoesNotContain(control, message);
        }
    }

    [Fact]
    public void Validator_PackedPageFileMayNotRepeatAcrossPagesOrVariants()
    {
        var doc = Packed(d => ToonAtlasTestKit.WithVariant(d, 1.5f, v => v with { Pages = [v.Pages[0] with { File = d.Variants[0].Pages[0].File }] }));
        AssertOnly(doc, ToonAtlasStage.Packed, "repetido em outra página");

        // o Windows ignora maiúsculas: HAND@1X_0.png e hand@1x_0.png são o mesmo arquivo
        var cased = Packed(d => ToonAtlasTestKit.WithVariant(d, 1.5f, v => v with { Pages = [v.Pages[0] with { File = "HAND@1X_0.png" }] }));
        AssertOnly(cased, ToonAtlasStage.Packed, "repetido em outra página");
    }

    [Theory]
    [InlineData(0, 128, "largura 0 fora do intervalo 1..4096")]
    [InlineData(4097, 128, "largura 4097 fora do intervalo 1..4096")]
    [InlineData(-1, 128, "largura -1 fora do intervalo 1..4096")]
    [InlineData(256, 0, "altura 0 fora do intervalo 1..4096")]
    [InlineData(256, 4097, "altura 4097 fora do intervalo 1..4096")]
    public void Validator_PackedPageSizeMustBeWithinOneAnd4096(int width, int height, string fragment)
    {
        var doc = Packed(d => ToonAtlasTestKit.WithVariant(d, 1f, v => v with { Pages = [v.Pages[0] with { Width = width, Height = height }] }));

        // a página inválida também deixaria os retângulos "fora"; essa verificação é pulada para a página inválida
        AssertOnly(doc, ToonAtlasStage.Packed, fragment);
    }

    [Fact]
    public void Validator_PackedPageBoundariesAreInclusive()
    {
        var job = new ToonAtlasDocument
        {
            Context = "grande",
            Drawings = [new ToonAtlasDrawing { Id = "tela", Width = 2048, Height = 1024, PivotX = 1024, PivotY = 512 }],
        };
        var doc = job with
        {
            Variants = [new ToonAtlasVariant { Scale = 1f, Pages = [new ToonAtlasPage { File = "grande@1x_0.png", Width = 4096, Height = 4096 }] }],
            Drawings = [job.Drawings[0] with { Rects = [ToonAtlasTestKit.Rect(1f, 0, 2048, 3072, 2048, 1024)] }],
        };

        AssertClean(doc, ToonAtlasStage.Packed);
        AssertOnly(MoveRect(doc, "tela", 1f, r => r with { Y = 3073 }), ToonAtlasStage.Packed, "fora da página 0 (4096x4096)");
    }

    [Fact]
    public void Validator_PackedNeedsExactlyOneRectPerVariantScale()
    {
        // falta o retângulo 1,5x
        var missing = ToonAtlasTestKit.WithDrawing(ToonAtlasTestKit.HandPacked(), "beta", d => d with { Rects = d.Rects.Where(r => r.Scale == 1f).ToList() });
        AssertOnly(missing, ToonAtlasStage.Packed, "desenho 'beta': esperado exatamente 1 rect na variante 1.5x, encontrado 0.");

        // retângulo repetido (idêntico): uma mensagem, sem cascata de sobreposição consigo mesmo
        var hand = ToonAtlasTestKit.HandPacked();
        var duplicate = hand.Drawings[0].Rects.Single(r => r.Scale == 1f);
        var repeated = ToonAtlasTestKit.WithDrawing(hand, "alfa", d => d with { Rects = [.. d.Rects, duplicate] });
        AssertOnly(repeated, ToonAtlasStage.Packed, "esperado exatamente 1 rect na variante 1x, encontrado 2");

        // sem nenhum retângulo: uma mensagem por variante (1x e 1,5x)
        var none = ToonAtlasTestKit.WithDrawing(hand, "alfa", d => d with { Rects = [] });
        Assert.Equal(2, ToonAtlasDocumentValidator.Validate(none, ToonAtlasStage.Packed).Count);
    }

    [Fact]
    public void Validator_PackedRectScaleNeedsAMatchingVariant()
    {
        var hand = ToonAtlasTestKit.HandPacked();
        var extra = hand.Drawings[0].Rects[0] with { Scale = 2f };
        var doc = ToonAtlasTestKit.WithDrawing(hand, "alfa", d => d with { Rects = [.. d.Rects, extra] });

        AssertOnly(doc, ToonAtlasStage.Packed, "rect de escala 2x sem variante correspondente");
    }

    [Theory]
    [InlineData(1, "aponta para a página 1, que não existe (a variante tem 1)")]
    [InlineData(7, "aponta para a página 7, que não existe")]
    [InlineData(-1, "aponta para a página -1, que não existe")]
    public void Validator_PackedRectPageMustExist(int page, string fragment)
    {
        var doc = MoveRect(ToonAtlasTestKit.HandPacked(), "alfa", 1f, r => r with { Page = page });
        AssertOnly(doc, ToonAtlasStage.Packed, fragment);
    }

    [Fact]
    public void Validator_PackedRectMustBeInsideItsPage()
    {
        var hand = ToonAtlasTestKit.HandPacked(); // 1x: página 256x128

        AssertOnly(MoveRect(hand, "alfa", 1f, r => r with { X = -1 }), ToonAtlasStage.Packed, "fora da página 0 (256x128)");
        AssertOnly(MoveRect(hand, "alfa", 1f, r => r with { Y = -1 }), ToonAtlasStage.Packed, "fora da página 0 (256x128)");
        AssertOnly(MoveRect(hand, "beta", 1f, r => r with { X = 256 - 48 + 1 }), ToonAtlasStage.Packed, "fora da página 0 (256x128)");
        AssertOnly(MoveRect(hand, "beta", 1f, r => r with { Y = 128 - 32 + 1 }), ToonAtlasStage.Packed, "fora da página 0 (256x128)");
        AssertOnly(MoveRect(hand, "alfa", 1f, r => r with { X = int.MaxValue }), ToonAtlasStage.Packed, "fora da página 0 (256x128)");
        AssertOnly(MoveRect(hand, "alfa", 1f, r => r with { Y = int.MinValue }), ToonAtlasStage.Packed, "fora da página 0 (256x128)");

        // limite exato: encostado nas bordas direita e inferior
        AssertClean(MoveRect(hand, "beta", 1f, r => r with { X = 256 - 48, Y = 128 - 32 }), ToonAtlasStage.Packed);
    }

    [Fact]
    public void Validator_PackedRectTouchingThePageEdgeIsInside()
    {
        var doc = new ToonAtlasDocument
        {
            Context = "borda",
            Variants = [new ToonAtlasVariant { Scale = 1f, Pages = [new ToonAtlasPage { File = "borda@1x_0.png", Width = 64, Height = 32 }] }],
            Drawings = [new ToonAtlasDrawing { Id = "a", Width = 64, Height = 32, Rects = [ToonAtlasTestKit.Rect(1f, 0, 0, 0, 64, 32)] }],
        };

        AssertClean(doc, ToonAtlasStage.Packed);
    }

    [Theory]
    [InlineData(63, 64)]
    [InlineData(64, 63)]
    [InlineData(65, 64)]
    [InlineData(0, 0)]
    [InlineData(70, 70)]
    public void Validator_PackedRectSizeMustEqualTheScaledLogicalSize(int width, int height)
    {
        var doc = MoveRect(ToonAtlasTestKit.HandPacked(), "alfa", 1f, r => r with { Width = width, Height = height });
        AssertOnly(doc, ToonAtlasStage.Packed, $"com tamanho {width}x{height}; esperado 64x64 (tamanho lógico 64x64)");
    }

    [Fact]
    public void Validator_PackedRectSizeUsesHalfAwayFromZeroRounding()
    {
        // gama tem 33x33 lógicos: 33 × 1,5 = 49,5 → 50 (e não 49, como arredondar-para-par faria)
        var hand = ToonAtlasTestKit.HandPacked();
        Assert.Equal(50, hand.Drawings[2].Rects.Single(r => r.Scale == 1.5f).Width);

        AssertOnly(MoveRect(hand, "gama", 1.5f, r => r with { Width = 49 }), ToonAtlasStage.Packed, "esperado 50x50");
    }

    [Fact]
    public void Validator_PackedRectsMayNotOverlapOnTheSamePageOfTheSameVariant()
    {
        var hand = ToonAtlasTestKit.HandPacked();
        var beta = hand.Drawings[1].Rects.Single(r => r.Scale == 1f); // (80, 4, 48x32)

        // põe alfa exatamente em cima de beta (1x)
        var overlapped = MoveRect(hand, "alfa", 1f, r => r with { X = beta.X, Y = beta.Y });
        AssertOnly(overlapped, ToonAtlasStage.Packed, "desenhos 'alfa' e 'beta' se sobrepõem na variante 1x, página 0.");

        // sobreposição de 1 px
        var onePixel = MoveRect(hand, "alfa", 1f, r => r with { X = beta.X + beta.Width - 1, Y = beta.Y });
        AssertOnly(onePixel, ToonAtlasStage.Packed, "se sobrepõem");

        // encostar (borda com borda) não é sobrepor
        var touching = MoveRect(hand, "alfa", 1f, r => r with { X = beta.X + beta.Width, Y = beta.Y });
        AssertClean(touching, ToonAtlasStage.Packed);

        // vizinhança só na vertical: alfa termina em Y = 68, gama começa em Y = 80; subir gama até encostar não sobrepõe
        AssertClean(MoveRect(hand, "gama", 1f, r => r with { Y = 68 }), ToonAtlasStage.Packed);
        AssertOnly(MoveRect(hand, "gama", 1f, r => r with { Y = 67 }), ToonAtlasStage.Packed, "desenhos 'alfa' e 'gama' se sobrepõem");
    }

    [Fact]
    public void Validator_PackedOverlapIgnoresOtherVariantsAndOtherPages()
    {
        // mesmas coordenadas em páginas diferentes da mesma variante e em variantes diferentes é normal
        var doc = new ToonAtlasDocument
        {
            Context = "dois",
            Variants =
            [
                new ToonAtlasVariant
                {
                    Scale = 1f,
                    Pages = [new ToonAtlasPage { File = "dois@1x_0.png", Width = 64, Height = 64 }, new ToonAtlasPage { File = "dois@1x_1.png", Width = 64, Height = 64 }],
                },
                new ToonAtlasVariant { Scale = 2f, Pages = [new ToonAtlasPage { File = "dois@2x_0.png", Width = 64, Height = 64 }] },
            ],
            Drawings =
            [
                new ToonAtlasDrawing { Id = "a", Width = 10, Height = 10, Rects = [ToonAtlasTestKit.Rect(1f, 0, 0, 0, 10, 10), ToonAtlasTestKit.Rect(2f, 0, 30, 30, 20, 20)] },
                new ToonAtlasDrawing { Id = "b", Width = 10, Height = 10, Rects = [ToonAtlasTestKit.Rect(1f, 1, 0, 0, 10, 10), ToonAtlasTestKit.Rect(2f, 0, 0, 0, 20, 20)] },
            ],
        };

        AssertClean(doc, ToonAtlasStage.Packed);

        // ... mas na mesma página da mesma variante, sim
        var clash = MoveRect(doc, "b", 1f, r => r with { Page = 0 });
        AssertOnly(clash, ToonAtlasStage.Packed, "desenhos 'a' e 'b' se sobrepõem na variante 1x, página 0.");
    }

    [Fact]
    public void Validator_PackedOverlapDetectionMatchesBruteForceOnRandomLayouts()
    {
        var rng = new Lcg(424242);
        var pair = new Regex(@"desenhos '(?<a>[^']+)' e '(?<b>[^']+)' se sobrepõem na variante 1x, página (?<p>\d+)\.", RegexOptions.CultureInvariant);
        var totalExpected = 0;
        for (var round = 0; round < 60; round++)
        {
            var count = rng.Next(2, 26);
            var drawings = new List<ToonAtlasDrawing>();
            for (var i = 0; i < count; i++)
            {
                var w = rng.Next(3, 13);
                var h = rng.Next(3, 13);
                drawings.Add(new ToonAtlasDrawing
                {
                    Id = $"d_{i}",
                    Width = w,
                    Height = h,
                    Rects = [ToonAtlasTestKit.Rect(1f, rng.Next(0, 2), rng.Next(0, 64 - w + 1), rng.Next(0, 64 - h + 1), w, h)],
                });
            }

            var doc = new ToonAtlasDocument
            {
                Context = "aleatorio",
                Variants =
                [
                    new ToonAtlasVariant
                    {
                        Scale = 1f,
                        Pages = [new ToonAtlasPage { File = "a@1x_0.png", Width = 64, Height = 64 }, new ToonAtlasPage { File = "a@1x_1.png", Width = 64, Height = 64 }],
                    },
                ],
                Drawings = drawings,
            };

            var expected = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < count; i++)
            {
                for (var j = i + 1; j < count; j++)
                {
                    var a = drawings[i].Rects[0];
                    var b = drawings[j].Rects[0];
                    if (a.Page == b.Page && a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height)
                        expected.Add($"d_{i}|d_{j}|{a.Page}");
                }
            }

            var messages = ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Packed);
            var actual = new HashSet<string>(StringComparer.Ordinal);
            foreach (var message in messages)
            {
                var match = pair.Match(message);
                if (!match.Success)
                    Assert.Fail($"mensagem inesperada na rodada {round}: {message}");

                var names = new[] { match.Groups["a"].Value, match.Groups["b"].Value };
                Array.Sort(names, (x, y) => int.Parse(x[2..], CultureInfo.InvariantCulture).CompareTo(int.Parse(y[2..], CultureInfo.InvariantCulture)));
                if (!actual.Add($"{names[0]}|{names[1]}|{match.Groups["p"].Value}"))
                    Assert.Fail($"par repetido na rodada {round}: {message}");
            }

            Assert.Equal(expected.OrderBy(s => s, StringComparer.Ordinal).ToArray(), actual.OrderBy(s => s, StringComparer.Ordinal).ToArray());
            totalExpected += expected.Count;
        }

        if (totalExpected <= 20)
            Assert.Fail("o gerador deveria produzir sobreposições suficientes para o teste valer");
    }

    [Fact]
    public void Validator_PackedOverlapDetectionFindsAPlantedPairAmongSixteenHundredRects()
    {
        // grade 40x40 de retângulos de 4x4 sem sobreposição + uma sobreposição plantada
        var drawings = new List<ToonAtlasDrawing>();
        for (var i = 0; i < 1600; i++)
        {
            drawings.Add(new ToonAtlasDrawing
            {
                Id = $"d_{i}",
                Width = 4,
                Height = 4,
                Rects = [ToonAtlasTestKit.Rect(1f, 0, (i % 40) * 5, (i / 40) * 5, 4, 4)],
            });
        }

        var clean = new ToonAtlasDocument
        {
            Context = "grade",
            Variants = [new ToonAtlasVariant { Scale = 1f, Pages = [new ToonAtlasPage { File = "grade@1x_0.png", Width = 256, Height = 256 }] }],
            Drawings = drawings,
        };
        AssertClean(clean, ToonAtlasStage.Packed);

        var planted = MoveRect(clean, "d_777", 1f, r => r with { X = ((1234 % 40) * 5) + 2, Y = ((1234 / 40) * 5) + 2 });
        var errors = ToonAtlasDocumentValidator.Validate(planted, ToonAtlasStage.Packed);
        Assert.Contains(errors, e => e.Contains("'d_777'", StringComparison.Ordinal) && e.Contains("'d_1234'", StringComparison.Ordinal));
    }

    [Fact]
    public void Validator_PackedRectsOfAnInvalidlySizedDrawingAreNotCheckedAgain()
    {
        var broken = ToonAtlasTestKit.WithDrawing(ToonAtlasTestKit.HandPacked(), "alfa", d => d with { Width = 0 });

        AssertOnly(broken, ToonAtlasStage.Packed, "largura 0 fora do intervalo 1..2048");
    }

    // ───────────────────────────── Validador: robustez ─────────────────────────────

    [Fact]
    public void Validator_NullEntriesAndNullListsNeverThrow()
    {
        var hollow = new ToonAtlasDocument
        {
            Context = "toon_lab",
            Variants = [null!, new ToonAtlasVariant { Scale = 1f, Pages = [null!] }],
            Drawings = [null!, new ToonAtlasDrawing { Id = "a", Width = 2, Height = 2, Sockets = [null!], Rects = [null!] }],
            Clips = [null!, new ToonAtlasClip { Id = "c", Fps = 12, Frames = null! }],
        };

        var errors = ToonAtlasDocumentValidator.Validate(hollow, ToonAtlasStage.Packed);

        Assert.Contains("variants[0]: entrada nula.", errors);
        Assert.Contains("desenhos[0]: entrada nula.", errors);
        Assert.Contains("clipes[0]: entrada nula.", errors);
        Assert.Contains(errors, e => e.Contains("socket #0 nulo", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("rect #0 nulo", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("página 0: entrada nula", StringComparison.Ordinal));

        var nullLists = new ToonAtlasDocument { Context = "x", Variants = null!, Drawings = null!, Clips = null! };
        Assert.Empty(ToonAtlasDocumentValidator.Validate(nullLists, ToonAtlasStage.Job));
        Assert.Single(ToonAtlasDocumentValidator.Validate(nullLists, ToonAtlasStage.Packed));

        var nullStrings = new ToonAtlasDocument
        {
            Context = null!,
            Drawings = [new ToonAtlasDrawing { Id = null!, Width = 2, Height = 2, Sockets = [new ToonAtlasSocket { Name = null! }] }],
            Clips = [new ToonAtlasClip { Id = null!, Fps = 12, Frames = [null!] }],
        };
        Assert.NotEmpty(ToonAtlasDocumentValidator.Validate(nullStrings, ToonAtlasStage.Job));
    }

    private static ToonAtlasDocument BrokenDrawings(int count) => new()
    {
        Context = "x",
        Drawings = Enumerable.Range(0, count).Select(i => new ToonAtlasDrawing { Id = $"d_{i}", Width = 0, Height = 1 }).ToList(),
    };

    [Fact]
    public void Validator_ViolationListIsBoundedAndSaysSo()
    {
        var over = ToonAtlasDocumentValidator.Validate(BrokenDrawings(1000), ToonAtlasStage.Job);
        Assert.Equal(ToonAtlasLimits.MaxReportedViolations + 1, over.Count);
        Assert.Contains("apenas as primeiras 200 foram listadas", over[^1], StringComparison.Ordinal);

        // exatamente no limite: sem linha-resumo; um acima: com a linha-resumo
        var exactly = ToonAtlasDocumentValidator.Validate(BrokenDrawings(ToonAtlasLimits.MaxReportedViolations), ToonAtlasStage.Job);
        Assert.Equal(ToonAtlasLimits.MaxReportedViolations, exactly.Count);
        Assert.DoesNotContain(exactly, e => e.Contains("há mais violações", StringComparison.Ordinal));

        var oneMore = ToonAtlasDocumentValidator.Validate(BrokenDrawings(ToonAtlasLimits.MaxReportedViolations + 1), ToonAtlasStage.Job);
        Assert.Equal(ToonAtlasLimits.MaxReportedViolations + 1, oneMore.Count);
        Assert.Contains("há mais violações", oneMore[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void Validator_DrawingAndClipCountLimitsAreReported()
    {
        var drawings = Enumerable.Range(0, ToonAtlasLimits.MaxDrawings + 1).Select(i => new ToonAtlasDrawing { Id = $"d_{i}", Width = 1, Height = 1 }).ToList();
        AssertOnly(new ToonAtlasDocument { Context = "x", Drawings = drawings }, ToonAtlasStage.Job, "excede o limite de 8192 por atlas");

        var clips = Enumerable.Range(0, ToonAtlasLimits.MaxClips + 1).Select(i => new ToonAtlasClip { Id = $"c_{i}", Fps = 0, Frames = ["d"] }).ToList();
        var errors = ToonAtlasDocumentValidator.Validate(new ToonAtlasDocument { Context = "x", Drawings = [new ToonAtlasDrawing { Id = "d", Width = 1, Height = 1 }], Clips = clips }, ToonAtlasStage.Job);
        Assert.Equal("clipes: 4097 excede o limite de 4096 por atlas.", Assert.Single(errors));
    }

    [Fact]
    public void Validator_PageCountPerVariantIsBounded()
    {
        var pages = Enumerable.Range(0, ToonAtlasLimits.MaxPagesPerVariant + 1)
            .Select(i => new ToonAtlasPage { File = $"p@1x_{i}.png", Width = 4, Height = 4 })
            .ToList();
        var doc = new ToonAtlasDocument { Context = "p", Variants = [new ToonAtlasVariant { Scale = 1f, Pages = pages }] };

        AssertOnly(doc, ToonAtlasStage.Packed, "33 páginas excedem o limite de 32");
    }

    [Fact]
    public void Validator_MessagesNeverEchoControlCharactersOrUnboundedText()
    {
        var evil = "ev\u0001il\r\n[ERRO] forjado\u202E" + new string('x', 400);
        var doc = ToonAtlasTestKit.ValidJob() with { Context = evil };
        var message = Assert.Single(ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Job));

        Assert.DoesNotContain('\r', message);
        Assert.DoesNotContain('\n', message);
        Assert.DoesNotContain('\u0001', message);
        Assert.DoesNotContain('\u202E', message);
        Assert.Contains("ev?il??[ERRO] forjado?", message, StringComparison.Ordinal);
        Assert.True(message.Length < 220, message.Length.ToString(CultureInfo.InvariantCulture));
        Assert.Contains("...", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validator_EveryMessageIsPortugueseAndCarriesNoEnglishTechnicalPhrases()
    {
        var chaos = ToonAtlasTestKit.HandPacked() with
        {
            SchemaVersion = 9,
            Context = "Ruim",
            Variants =
            [
                new ToonAtlasVariant { Scale = 4f, Pages = [new ToonAtlasPage { File = "../x", Width = 0, Height = 9999 }] },
                new ToonAtlasVariant { Scale = 1f, Pages = [] },
            ],
            Drawings =
            [
                new ToonAtlasDrawing { Id = "Ruim", Width = 0, Height = 9999, PivotX = float.NaN, Sockets = [new ToonAtlasSocket { Name = "Ruim", X = float.NaN, Rotation = 999 }], Rects = [new ToonAtlasRect { Scale = 9f }] },
                new ToonAtlasDrawing { Id = "bom", Width = 8, Height = 8, PivotX = 99, Sockets = [new ToonAtlasSocket { Name = "ok", X = 99, Y = 99 }, new ToonAtlasSocket { Name = "ok" }], Rects = [ToonAtlasTestKit.Rect(1f, 3, 0, 0, 1, 1)] },
            ],
            Clips = [new ToonAtlasClip { Id = "Ruim", Fps = 7, Loop = (ToonLoopMode)9, Cadence = (ToonClipCadence)9, Frames = [] }],
        };

        var errors = ToonAtlasDocumentValidator.Validate(chaos, ToonAtlasStage.Packed);
        Assert.True(errors.Count >= 12, errors.Count.ToString(CultureInfo.InvariantCulture));

        string[] english = ["invalid", "must", "missing", "not found", "expected", "should", "duplicate ", "out of range", "exceeds", "overlap"];
        Assert.All(errors, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e));
            Assert.DoesNotContain(english, w => e.Contains(w, StringComparison.OrdinalIgnoreCase));
        });
    }

    // ───────────────────────────── Integração com o empacotador ─────────────────────────────

    [Fact]
    public void Integration_PackerOutputAlwaysValidatesAsAPackedAtlasAndSurvivesJson()
    {
        var rng = new Lcg(20240607);
        float[][] scaleSets = [[1f], [1f, 1.5f], [1f, 2f], [1f, 1.5f, 2f, 3f], [1f, 3f]];
        for (var round = 0; round < 40; round++)
        {
            var count = rng.Next(1, 40);
            var drawings = new List<ToonAtlasDrawing>();
            for (var i = 0; i < count; i++)
            {
                var w = rng.Next(1, 220);
                var h = rng.Next(1, 220);
                drawings.Add(new ToonAtlasDrawing
                {
                    Id = $"d_{i:D3}",
                    Width = w,
                    Height = h,
                    PivotX = w / 2f,
                    PivotY = h,
                    Sockets = i % 3 == 0 ? [new ToonAtlasSocket { Name = "mouth", X = w / 2f, Y = h / 3f, Rotation = rng.Next(-180, 181) }] : [],
                });
            }

            var job = new ToonAtlasDocument
            {
                Context = $"ctx_{round}",
                Drawings = drawings,
                Clips = [new ToonAtlasClip { Id = "all", Fps = 0, Frames = drawings.Select(d => d.Id).ToList() }],
            };
            Assert.Empty(ToonAtlasDocumentValidator.Validate(job, ToonAtlasStage.Job));

            var packed = ToonAtlasTestKit.PackWithRealPacker(job, scaleSets[round % scaleSets.Length]);
            var errors = ToonAtlasDocumentValidator.Validate(packed, ToonAtlasStage.Packed);
            if (errors.Count != 0)
                Assert.Fail($"rodada {round}: {string.Join(" | ", errors)}");

            var reread = ToonAtlasDocument.Parse(packed.ToJson());
            Assert.Equal(packed.ToJson(), reread.ToJson());
            Assert.Empty(ToonAtlasDocumentValidator.Validate(reread, ToonAtlasStage.Packed));
        }
    }

    // ───────────────────────────── Nomenclatura e segurança de nomes ─────────────────────────────

    [Fact]
    public void Naming_IdPatternMatchesTheSpecRegexExceptForTheTrailingNewlineQuirk()
    {
        var spec = new Regex(@"\A[a-z0-9]+(_[a-z0-9]+)*\z", RegexOptions.CultureInvariant);
        const string alphabet = "az09_-Z \n\u00e9\u212a";
        var rng = new Lcg(7);
        for (var i = 0; i < 4000; i++)
        {
            var length = rng.Next(0, 8);
            var chars = new char[length];
            for (var k = 0; k < length; k++)
                chars[k] = alphabet[rng.Next(0, alphabet.Length)];

            var candidate = new string(chars);
            if (spec.IsMatch(candidate) != ToonAtlasNaming.IsValidId(candidate))
                Assert.Fail($"divergência para '{candidate}'");
        }

        // o quirk do "$" do .NET: "idle\n" casaria ^...$ mas não é um ID válido
        Assert.Matches(new Regex("^[a-z0-9]+(_[a-z0-9]+)*$"), "idle\n");
        Assert.False(ToonAtlasNaming.IsValidId("idle\n"));
        Assert.False(ToonAtlasNaming.IsValidId(null));
    }

    [Fact]
    public void Naming_SocketPatternMatchesTheSpecRegex()
    {
        var spec = new Regex(@"\A[a-z]+(_[a-z0-9]+)*\z", RegexOptions.CultureInvariant);
        const string alphabet = "az09_-Z \n";
        var rng = new Lcg(11);
        for (var i = 0; i < 4000; i++)
        {
            var length = rng.Next(0, 8);
            var chars = new char[length];
            for (var k = 0; k < length; k++)
                chars[k] = alphabet[rng.Next(0, alphabet.Length)];

            var candidate = new string(chars);
            if (spec.IsMatch(candidate) != ToonAtlasNaming.IsValidSocketName(candidate))
                Assert.Fail($"divergência para '{candidate}'");
        }

        Assert.False(ToonAtlasNaming.IsValidSocketName(null));
    }

    [Theory]
    [InlineData("toon_lab@1x_0.png", true)]
    [InlineData("toon_lab@1.5x_12.png", true)]
    [InlineData("Toon-Lab@3x_0.PNG", true)]
    [InlineData("a.png", true)]
    [InlineData("a.b.png", true)]
    [InlineData("a.png.png", true)]
    [InlineData("", false)]
    [InlineData("a", false)]
    [InlineData("a.jpg", false)]
    [InlineData("png", false)]
    [InlineData(".png", false)]
    [InlineData("..", false)]
    [InlineData("../a.png", false)]
    [InlineData("..\\a.png", false)]
    [InlineData("a/b.png", false)]
    [InlineData("a\\b.png", false)]
    [InlineData("C:\\a.png", false)]
    [InlineData("c:a.png", false)]
    [InlineData("a.png:ads", false)]
    [InlineData("a..b.png", false)]
    [InlineData("a.png.", false)]
    [InlineData("a.png\n", false)]
    [InlineData("tab\t.png", false)]
    [InlineData("é.png", false)]
    [InlineData("a<b.png", false)]
    [InlineData("a|b.png", false)]
    [InlineData("CON.png", false)]
    [InlineData("con.png", false)]
    [InlineData("Prn.png", false)]
    [InlineData("AUX.png", false)]
    [InlineData("nul.png", false)]
    [InlineData("COM1.png", false)]
    [InlineData("com9.png", false)]
    [InlineData("LPT5.png", false)]
    [InlineData("com.png", true)]
    [InlineData("console.png", true)]
    [InlineData("com10.png", true)]
    public void Naming_PlainPngFileNameRejectsTraversalDrivesStreamsAndDevices(string name, bool expected)
    {
        Assert.Equal(expected, ToonAtlasNaming.IsPlainPngFileName(name));
    }

    [Fact]
    public void Naming_OnlyAsciiLettersDigitsUnderscoreAtHyphenAndDotAreAcceptedInANameBody()
    {
        for (var code = 0; code < 0x200; code++)
        {
            var c = (char)code;
            var isAllowedAscii = c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '@' or '-' or '.';
            Assert.Equal(isAllowedAscii, ToonAtlasNaming.IsPlainFileName($"a{c}b"));
        }

        foreach (var c in new[] { '\u2028', '\u2029', '\u202e', '\u200b', '\ufeff', '\uff0e', '\uff0f', '\u2024' })
            Assert.False(ToonAtlasNaming.IsPlainFileName($"a{c}b.png"));
    }

    [Fact]
    public void Naming_PlainFileNameLengthIsBoundedAndNullIsRejected()
    {
        Assert.True(ToonAtlasNaming.IsPlainFileName(new string('a', ToonAtlasLimits.MaxFileNameLength)));
        Assert.False(ToonAtlasNaming.IsPlainFileName(new string('a', ToonAtlasLimits.MaxFileNameLength + 1)));
        Assert.False(ToonAtlasNaming.IsPlainFileName(null));
        Assert.False(ToonAtlasNaming.IsPlainPngFileName(null));
        Assert.True(ToonAtlasNaming.IsPlainFileName("notes.txt"));
        Assert.False(ToonAtlasNaming.IsPlainPngFileName("notes.txt"));
    }

    [Fact]
    public void Naming_GeneratedFileNamesFollowThePipelineContract()
    {
        Assert.Equal("toon_lab.atlas.json", ToonAtlasNaming.AtlasFileName("toon_lab"));
        Assert.Equal("toon_lab@1x_0.png", ToonAtlasNaming.PageFileName("toon_lab", 1f, 0));
        Assert.Equal("toon_lab@1.5x_3.png", ToonAtlasNaming.PageFileName("toon_lab", 1.5f, 3));
        Assert.Equal("prop_star_coin_00@2x.png", ToonAtlasNaming.ExportFileName("prop_star_coin_00", 2f));
        Assert.Equal("prop_star_coin_00@1.5x.png", ToonAtlasNaming.ExportFileName("prop_star_coin_00", 1.5f));

        Assert.All(ToonRenderProfiles.AtlasScales, scale =>
        {
            Assert.True(ToonAtlasNaming.IsPlainPngFileName(ToonAtlasNaming.PageFileName("ilha3", scale, 11)));
            Assert.True(ToonAtlasNaming.IsPlainPngFileName(ToonAtlasNaming.ExportFileName("chr_lala_idle_00", scale)));
        });

        Assert.Throws<ArgumentException>(() => ToonAtlasNaming.PageFileName("Ruim", 1f, 0));
        Assert.Throws<ArgumentException>(() => ToonAtlasNaming.PageFileName("../x", 1f, 0));
        Assert.Throws<ArgumentException>(() => ToonAtlasNaming.ExportFileName("a/b", 1f));
        Assert.Throws<ArgumentException>(() => ToonAtlasNaming.AtlasFileName(""));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasNaming.PageFileName("toon_lab", 1f, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasNaming.PageFileName("toon_lab", 0f, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasNaming.ScaleText(float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasNaming.ScaleText(float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasNaming.ScaleText(-1f));
    }

    [Theory]
    [InlineData("0.5", 0.5f, true)]
    [InlineData("1", 1f, true)]
    [InlineData("1.0", 1f, true)]
    [InlineData("1.5", 1.5f, true)]
    [InlineData("2", 2f, true)]
    [InlineData("3", 3f, true)]
    [InlineData(" 2 ", 2f, true)]
    [InlineData("1,5", 0f, false)]
    [InlineData("1.25", 0f, false)]
    [InlineData("4", 0f, false)]
    [InlineData("0", 0f, false)]
    [InlineData("-1", 0f, false)]
    [InlineData("NaN", 0f, false)]
    [InlineData("Infinity", 0f, false)]
    [InlineData("abc", 0f, false)]
    [InlineData("", 0f, false)]
    [InlineData("  ", 0f, false)]
    [InlineData(null, 0f, false)]
    public void Naming_ScaleTextParsesOnlyPipelineScalesWithoutCulture(string? text, float expected, bool ok)
    {
        Assert.Equal(ok, ToonAtlasNaming.TryParseScale(text, out var scale));
        Assert.Equal(expected, scale);
    }

    [Fact]
    public void Limits_MatchTheDocumentedPipelineNumbers()
    {
        Assert.Equal(2048, ToonAtlasLimits.MaxLogicalDrawingSize);
        Assert.Equal(4096, ToonAtlasLimits.MaxPageSize);
        Assert.Equal(256, ToonAtlasLimits.MaxFramesPerClip);
        Assert.Equal(4, ToonAtlasLimits.BytesPerPixel);
        Assert.Equal(1, ToonAtlasDocument.CurrentSchemaVersion);
        Assert.Equal<int>([0, 6, 8, 12, 24], ToonAtlasDocumentValidator.AllowedClipFps);
        Assert.All(ToonAssetManifestValidator.AllowedFps, fps => Assert.Contains(fps, ToonAtlasDocumentValidator.AllowedClipFps));
        Assert.True(ToonAtlasLimits.MaxPackItems >= ToonAtlasLimits.MaxDrawings);
    }
}
