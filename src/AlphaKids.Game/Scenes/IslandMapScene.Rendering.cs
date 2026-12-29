using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

public sealed partial class IslandMapScene
{
    private readonly StageGuide _flyingGuide = new();

    // Altura do Tico texturizado e onde ele se agarra ao galho, em relação ao ponto do anfitrião
    private const float TicoHostHeight = 100f;
    private const float IslandHostHeight = 122f;
    private const float IslandCoHostHeight = 106f;
    private static readonly Vector2 TicoFeetOffset = new(0f, 20f);
    private static readonly Vector2 IslandHostFeetOffset = new(0f, 32f);

    private TicoHostActor? _ticoHost;
    private IslandHostActor? _islandHost;
    private IslandHostActor? _islandCoHost;

    /// <summary>Tico texturizado da Ilha 1; <c>null</c> nas outras ilhas ou sem o rig local.</summary>
    internal TicoHostActor? TicoHost => _ticoHost;

    /// <summary>Anfitrião animado texturizado das Ilhas 2–5 (<c>host_caju</c>, <c>host_capivara</c>, <c>host_pipoca</c>, <c>host_saci</c>).</summary>
    internal IslandHostActor? IslandHost => _islandHost;

    /// <summary>Co-anfitrião animado da Ilha 5 (<c>host_boibumba</c> ao lado do Saci).</summary>
    internal IslandHostActor? IslandCoHost => _islandCoHost;

    internal Vector2 HostAnchor() => _painted is not null
        ? _paintedHostAnchor
        : _praiaTerrain3D is not null
        ? _praiaTerrain3D.GetTicoWelcomeScreenPos() + new Vector2(0f, -26f)
        : _biomeTerrain3D is not null
            ? _biomeTerrain3D.GetHostScreenPos() + new Vector2(0f, -24f)
            : new Vector2(124f, 340f);

    /// <summary>Relógio dos enfeites do mapa: parado no modo de conforto visual.</summary>
    private float AmbientTime => Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time;

    private (string Label, Color Accent, SfxId Sfx, string Whisper, string Speech) HostLines() => _worldId switch
    {
        1 => ("Tico Tucano", Theme.Orange, SfxId.Pop,
            "Tico Tucano: \"Atchim! Clac! Acenda as 5 lentes do Farol do A-E-I-O-U!\"",
            "O Tico Tucano espirrou! Atchim! Clac! Acenda as cinco lentes coloridas do Farol do A, E, I, O, U!"),
        2 => ("Caju Sapo", Theme.Green, SfxId.Drum,
            "Caju Sapo: \"Poim! Vamos saltar pelas sílabas até a Grande Samaúma!\"",
            "Poim! O Caju Sapo bateu o papo-tambor! Vamos pular pelas famílias silábicas da Floresta Amazônica!"),
        3 => ("Dona Capivara", Theme.Red, SfxId.Sparkle,
            "Dona Capivara: \"No compasso da sanfona, cada palavra vira festa no Arraial!\"",
            "Dona Capivara abriu a sanfona de oito baixos! Vamos ler palavras no compasso da festa junina!"),
        4 => ("Pipoca", Theme.Pink, SfxId.Splash,
            "Pipoca: \"Tchibum! Os dígrafos brilham no Encontro das Águas!\"",
            "Tchibum! O boto Pipoca deu uma pirueta no rio! Vamos desvendar os dígrafos juntos!"),
        _ => ("Saci & Boi Estrela", Theme.Purple, SfxId.Drum,
            "Saci & Boi Estrela: \"O Vento das Frases chegou! Leia e ilumine o Sítio!\"",
            "O Saci girou no redemoinho e o Boi Estrela dançou! Vamos ler frases brilhantes no Sítio do Folclore!"),
    };

    private Rectangle HostTagRect(Vector2 anchor)
    {
        var tagW = _worldId == 5 ? 132f : 114f;
        return new Rectangle(anchor.X - (tagW * 0.5f) + (_worldId == 5 ? 8f : 0f), anchor.Y + 34f, tagW, 22f);
    }

    private void EnterTicoHost()
    {
        // No mapa pintado com o anfitrião em sprite o Tico do rig nem é carregado
        _ticoHost = _worldId == 1 && _painted is not { Host.IsEmpty: false } ? TicoHostActor.TryCreate(Services) : null;

        // Voltando de uma etapa concluída ele comemora; chegando na ilha, só acena
        if (string.IsNullOrWhiteSpace(_newlyCompletedStageId))
            _ticoHost?.Greet();
        else
            _ticoHost?.Celebrate();

        UpdateTicoHost(0f);
    }

    internal void UpdateTicoHost(float dt) =>
        _ticoHost?.Update(dt, HostAnchor() + TicoFeetOffset, TicoHostHeight, Services.QualityManager.ActiveProfile);

    private void EnterIslandHosts()
    {
        ReleaseIslandHosts();
        var (primaryId, secondaryId) = IslandHostActor.HostIdsForWorld(_worldId);
        if (primaryId is null)
            return;

        // Residência estrita: descarrega todos os outros anfitriões antes de criar o da ilha atual
        IslandHostActor.UnloadAllExcept(Services.ToonAtlases);
        _islandHost = IslandHostActor.TryCreate(Services, primaryId);
        _islandCoHost = secondaryId is not null ? IslandHostActor.TryCreate(Services, secondaryId) : null;

        var celebrate = !string.IsNullOrWhiteSpace(_newlyCompletedStageId);
        if (celebrate)
        {
            _islandHost?.Celebrate();
            _islandCoHost?.Celebrate();
        }
        else
        {
            _islandHost?.Greet();
            _islandCoHost?.Greet();
        }

        UpdateIslandHosts(0f);
    }

    internal void UpdateIslandHosts(float dt)
    {
        if (_islandHost is null && _islandCoHost is null)
            return;

        var anchor = HostAnchor();
        var profile = Services.QualityManager.ActiveProfile;
        var inwardFacing = anchor.X > VirtualScreen.Width * 0.5f ? -1 : 1;

        if (_islandHost is not null)
        {
            _islandHost.Facing = inwardFacing;
            var offsetX = _islandCoHost is not null ? -32f : 0f;
            _islandHost.Update(dt, anchor + IslandHostFeetOffset + new Vector2(offsetX, 0f), _islandCoHost is not null ? 114f : IslandHostHeight, profile);
        }

        if (_islandCoHost is not null)
        {
            _islandCoHost.Facing = inwardFacing;
            _islandCoHost.Update(dt, anchor + IslandHostFeetOffset + new Vector2(38f, 2f), IslandCoHostHeight, profile);
        }
    }

    private void ReleaseIslandHosts()
    {
        _islandHost?.Release();
        _islandHost = null;
        _islandCoHost?.Release();
        _islandCoHost = null;
        IslandHostActor.UnloadAllExcept(Services.ToonAtlases);
    }

    internal void HandleHostTap()
    {
        // Fora da faixa do mapa (câmera arrastada) o toque é da barra superior ou do cartão da etapa
        if (!Input.Pressed || Input.Mouse.Y is <= 82f or >= 568f)
            return;

        // As etapas do mapa pintado têm prioridade sobre o anfitrião
        if (_painted is not null && IsOnPaintedStage(Input.Mouse))
            return;

        var anchor = HostAnchor();
        // A malha soma área ao círculo de 48 px, nunca tira: ao lado do corpo o toque continua valendo
        var onBody = (_ticoHost is { } tico && tico.HitTest(Input.Mouse))
            || (_islandHost is { } host && host.HitTest(Input.Mouse))
            || (_islandCoHost is { } coHost && coHost.HitTest(Input.Mouse))
            || Input.IsHoverCircle(anchor, 48f)
            || (_painted is { Host.IsEmpty: false } art && Input.IsHover(PaintedHostBounds(art.Host, anchor)));
        if (!(onBody || Input.IsHover(HostTagRect(anchor))) || !Input.ConsumeClick())
            return;

        var (_, _, sfx, whisper, speech) = HostLines();
        _hostReactionTimer = 0.95f;
        Services.Sfx.Play(sfx);
        if (!Services.QualityManager.ActiveProfile.VisualComfortModeActive)
            Particles.BurstSparkles(anchor + new Vector2(18f, -10f), Theme.Yellow, 14, 85f);
        _statusWhisper = whisper;
        _whisperTimer = 3.8f;
        Services.Speech.Speak(speech, interrupt: true);
        _ticoHost?.Sneeze();
        _islandHost?.React();
        _islandCoHost?.React();
    }

    private void DrawBiomeHost()
    {
        var anchor = HostAnchor();
        var reacting = _hostReactionTimer > 0f;
        var (hostLabel, accent, _, _, _) = HostLines();

        // Ilhas 2–5: quando o rig texturizado do anfitrião está residente, substitui o recorte estático do mapa pintado
        if (_worldId is >= 2 and <= 5 && _islandHost is { IsDrawable: true })
        {
            _islandHost.Draw();
            if (_islandCoHost is { IsDrawable: true })
                _islandCoHost.Draw();
        }
        else
        {
            switch (DrawPaintedHost(anchor, reacting) ? 0 : _worldId)
            {
                case 0:
                    break;
                case 1 when _ticoHost is { IsDrawable: true }:
                    _ticoHost.Draw();
                    break;
                case 1:
                    // No modo de conforto o tucano vetorial não treme
                    var sneezing = reacting && !Services.QualityManager.ActiveProfile.VisualComfortModeActive;
                    CastRenderer.DrawTicoTucano(anchor, 0.72f, AmbientTime, flipX: false, sneezing);
                    break;
                case 2:
                    CastRenderer.DrawCajuSapo(anchor + new Vector2(0f, 8f), 0.78f, AmbientTime, puffing: reacting);
                    break;
                case 3:
                    CastRenderer.DrawDonaCapivara(anchor + new Vector2(0f, 2f), 0.74f, AmbientTime, playingAccordion: reacting);
                    break;
                case 4:
                    CastRenderer.DrawPipocaHost(anchor + new Vector2(4f, 6f), 0.76f, AmbientTime, spinning: reacting);
                    break;
                default:
                    CastRenderer.DrawSaciAndBoiEstrela(anchor + new Vector2(10f, 2f), 0.68f, AmbientTime, dancing: reacting);
                    break;
            }
        }

        var tagRect = HostTagRect(anchor);
        Shapes.DrawCard(tagRect, Theme.Panel.WithAlpha(0.94f), accent, 0.5f, 1.5f, shadow: false);
        Text.DrawInRect(hostLabel, tagRect, 12f, accent.Darken(0.25f), bold: true);
    }

    private static string GetIslandWelcomeSpeech(int worldId) => worldId switch
    {
        1 => "Bem-vindo à Praia das Vogais! O Tico Tucano está esperando você. Vamos acender o Farol do A, E, I, O, U!",
        2 => "Bem-vindo à Floresta Amazônica! O Caju Sapo está esperando você. Vamos explorar as consoantes e sílabas!",
        3 => "Bem-vindo ao Arraial Junino! A Dona Capivara já pegou a sanfona. Vamos ler palavras juntos!",
        4 => "Bem-vindo ao Rio dos Botos! O boto Pipoca está esperando você. Vamos desvendar os dígrafos no Encontro das Águas!",
        _ => "Bem-vindo ao Sítio do Folclore! O Saci e o Boi Estrela querem ler frases mágicas com você!",
    };

    private void DrawFlyingLalaOnMap()
    {
        Vector2 shadowPos;
        Vector2 birdPos;
        var groundWorld = new Vector3(_lastFlightPose.WorldPosition.X, _lastFlightPose.GroundY + 0.04f, _lastFlightPose.WorldPosition.Z);
        var airWorld = _lastFlightPose.WorldPosition + new Vector3(0f, 0.55f, 0f);

        if (_painted is not null)
        {
            // Pousada, ela fica de lado para não cobrir o número do nó
            shadowPos = ScreenPoint(groundWorld) + new Vector2(-_avatarFacingDir * _painted.NodeSize * 0.45f, 4f);
            birdPos = shadowPos - new Vector2(0f, 28f + (_lastFlightPose.Altitude * FlightLift));
        }
        else if (_praiaTerrain3D is not null)
        {
            shadowPos = _praiaTerrain3D.WorldToScreen(groundWorld);
            birdPos = _praiaTerrain3D.WorldToScreen(airWorld);
        }
        else if (_biomeTerrain3D is not null)
        {
            shadowPos = _biomeTerrain3D.WorldToScreen(groundWorld);
            birdPos = _biomeTerrain3D.WorldToScreen(airWorld);
        }
        else
        {
            shadowPos = _avatarPos;
            birdPos = _avatarPos + new Vector2(0f, -42f);
        }

        // Voo da Lalá texturizada com a sombra de altitude; sem a arte, o voo vetorial
        if (Raylib.IsWindowReady())
        {
            VectorArt.SoftShadow(
                shadowPos, 20f * _lastFlightPose.ShadowScale, 6f * _lastFlightPose.ShadowScale, _lastFlightPose.ShadowAlpha);
        }

        if (!Raylib.IsWindowReady() || !_flyingGuide.TryShowFlying(Services, birdPos, 0.58f, _lastFlightPose, Time))
            MascotRenderer.DrawFlying(birdPos, shadowPos, 0.58f, _lastFlightPose, AmbientTime, isSpeaking: Services.Speech.IsSpeaking);
    }

    private void DrawXpbdFestiveRopes()
    {
        ReadOnlySpan<Color> flagColors = [Theme.Red, Theme.Yellow, Theme.Primary, Theme.Green, Theme.Pink, Theme.Orange];

        foreach (var rope in _ropes)
        {
            if (rope.Kind != XpbdRopeKind.FestiveBunting) continue;

            for (var i = 0; i < rope.Count - 1; i++)
            {
                var p0 = _xpbd.GetPosition(rope.StartIndex + i);
                var p1 = _xpbd.GetPosition(rope.StartIndex + i + 1);
                Raylib.DrawLineEx(p0, p1, 2.5f, Theme.Wood.Darken(0.2f));

                // Hanging colorful triangular bandeirinha swinging along the XPBD rope!
                var mid = (p0 + p1) * 0.5f;
                var seg = p1 - p0;
                var len = MathF.Max(1f, seg.Length());
                var perp = new Vector2(-seg.Y / len, seg.X / len);
                if (perp.Y < 0f) perp = -perp;

                var tip = mid + (perp * 22f);
                var col = flagColors[(i + rope.StartIndex) % flagColors.Length];
                Raylib.DrawTriangle(p0 + (seg * 0.14f), tip, p0 + (seg * 0.86f), col);
                Raylib.DrawTriangle(p0 + (seg * 0.86f), tip, p0 + (seg * 0.14f), col);
            }
        }
    }

    private void DrawStageNodes(ChildProfile profile)
    {
        var darkWorld = _map.Theme == WorldTheme.Folclore;

        // Por índice: percorrer a interface criaria um enumerador a cada quadro
        for (var index = 0; index < _map.Nodes.Count; index++)
        {
            var node = _map.Nodes[index];
            var pos = GetNodeScreenPos(node);
            var unlocked = _unlockedIds.Contains(node.Id);
            var stars = _map.GetBestStars(profile, node.Id);
            var isSelected = string.Equals(node.Id, _selectedStageId, StringComparison.OrdinalIgnoreCase);
            var isRecommended = string.Equals(node.Id, _recommendedStageId, StringComparison.OrdinalIgnoreCase);
            var radius = node.Kind == StageNodeKind.BossGate ? 35f : 28f;

            var hover = Input.IsHoverCircle(pos, radius + 12f);
            var rDraw = radius * (hover && unlocked ? 1.10f : isSelected ? 1.06f : 1f);

            // Soft ground shadow
            Raylib.DrawEllipseV(pos + new Vector2(0f, rDraw * 0.72f), rDraw * 1.05f, rDraw * 0.36f, new Color(25, 20, 38, 65));

            // Glowing beacon halo for selected / recommended / bonus station
            if (unlocked && (isSelected || isRecommended || node.Kind == StageNodeKind.Bonus))
            {
                var pulse = 0.65f + (0.35f * MathF.Sin(AmbientTime * 4.5f));
                var haloCol = isSelected ? Theme.Yellow : node.Kind == StageNodeKind.Bonus ? Theme.Orange : Theme.Green;
                Raylib.DrawCircleV(pos, rDraw + 9f + (3f * pulse), haloCol.WithAlpha(0.28f * pulse));
            }

            var fill = !unlocked
                ? Theme.Gray.Lighten(0.18f)
                : node.Kind switch
                {
                    StageNodeKind.BossGate => Theme.Orange,
                    StageNodeKind.Bonus => Theme.Yellow,
                    StageNodeKind.Remediation => Theme.Sea,
                    _ => stars > 0 ? Theme.Green : Theme.Primary,
                };
            var border = isSelected ? Theme.Yellow : fill.Darken(0.28f);

            // 3D stone pedestal lip + vibrant top medallion
            Raylib.DrawCircleV(pos + new Vector2(0f, 5f), rDraw, fill.Darken(0.32f));
            Raylib.DrawCircleV(pos, rDraw, fill);
            Raylib.DrawCircleLinesV(pos, rDraw, border);
            Raylib.DrawCircleV(pos, rDraw * 0.78f, fill.Lighten(0.14f));
            Raylib.DrawEllipseV(pos + new Vector2(-rDraw * 0.18f, -rDraw * 0.42f), rDraw * 0.38f, rDraw * 0.16f, Color.White.WithAlpha(0.32f));

            // Center emblem (number / star / crown / lock)
            if (!unlocked)
            {
                DrawMiniPadlock(pos, Theme.TextSoft);
            }
            else if (node.Kind == StageNodeKind.BossGate)
            {
                Shapes.DrawStar(pos, 18f, Color.White, MathF.Sin(AmbientTime * 2f) * 8f);
            }
            else if (node.Kind == StageNodeKind.Bonus)
            {
                Shapes.DrawSparkle(pos, 17f, Color.White, AmbientTime * 26f);
            }
            else if (node.Kind == StageNodeKind.Remediation)
            {
                Text.DrawCentered("+", pos, 28f, Color.White, bold: true);
            }
            else
            {
                var label = index < _orderLabels.Length ? _orderLabels[index] : string.Empty;
                Text.DrawCentered(label, pos, 24f, Color.White, bold: true);
            }

            // Completed stage waving pennant flag!
            if (stars > 0)
            {
                var justDone = string.Equals(node.Id, _newlyCompletedStageId, StringComparison.OrdinalIgnoreCase);
                var flagScale = justDone ? Math.Clamp(_flagRaiseProgress, 0.05f, 1.15f) : 1f;
                DrawStageFlag(pos + new Vector2(rDraw * 0.62f, -rDraw * 0.35f), fill, flagScale);
            }

            // 3 miniature star indicators hovering neatly above unlocked stages
            if (unlocked)
            {
                for (var s = 0; s < 3; s++)
                {
                    var sx = pos.X + ((s - 1) * 16f);
                    var sy = pos.Y - rDraw - 14f - (s == 1 ? 4f : 0f);
                    var lit = s < stars;
                    Shapes.DrawStar(new Vector2(sx, sy), lit ? 7.5f : 6.2f, lit ? Theme.Yellow : Theme.Gray.WithAlpha(0.65f), outlineOnly: !lit);
                }
            }

            // High-contrast crisp stage label pill beneath pedestal
            var labelW = Math.Clamp((node.Title.Length * 8.2f) + 22f, 112f, 206f);
            var labelRect = new Rectangle(pos.X - (labelW * 0.5f), pos.Y + rDraw + 8f, labelW, 26f);
            var pillFill = isSelected
                ? Theme.Yellow.Lighten(0.55f)
                : darkWorld
                    ? Theme.Panel.WithAlpha(0.92f)
                    : Theme.Panel.WithAlpha(0.90f);
            Raylib.DrawRectangleRounded(labelRect, 0.5f, 6, pillFill);
            Raylib.DrawRectangleRoundedLinesEx(labelRect, 0.5f, 6, isSelected ? 2f : 1.2f, isSelected ? Theme.Orange : border.WithAlpha(0.55f));
            Text.DrawInRect(node.Title, labelRect, 13.5f, unlocked ? Theme.Text : Theme.TextSoft, bold: isSelected || unlocked);

            if (HandleNodeClick(node, unlocked, isSelected, pos, radius + 12f, labelRect))
                return;
        }
    }

    // Mesmo toque nos dois mapas; verdadeiro quando a etapa foi lançada e a cena está de saída
    private bool HandleNodeClick(StageNode node, bool unlocked, bool isSelected, Vector2 pos, float hitRadius, Rectangle labelRect)
    {
        if (!(Input.ClickedInCircle(pos, hitRadius) || Input.ClickedIn(labelRect)))
            return false;

        if (!unlocked)
        {
            Services.Sfx.Play(SfxId.TryAgain);
            _statusWhisper = node.Kind == StageNodeKind.Bonus
                ? $"Conquiste {node.RequiredStarsToUnlock} estrelas nesta ilha para abrir o bônus!"
                : "Complete a etapa anterior para abrir este caminho!";
            _whisperTimer = 3.0f;
            Services.Speech.Speak(_statusWhisper, interrupt: true);
        }
        else if (isSelected && !_lalaFlight.IsInFlight && string.Equals(_currentStageId, node.Id, StringComparison.OrdinalIgnoreCase))
        {
            LaunchSelectedStage();
            return true;
        }
        else
        {
            SelectAndWalkTo(node);
        }

        return false;
    }

    private void DrawStageFlag(Vector2 poleBase, Color accent, float scale)
    {
        var h = 34f * scale;
        var top = poleBase + new Vector2(0f, -h);
        Raylib.DrawLineEx(poleBase, top, 3f, Theme.Wood.Darken(0.2f));
        var wave = MathF.Sin((AmbientTime * 5.2f) + poleBase.X) * 3.5f;
        var tip = top + new Vector2(22f * scale, (7f * scale) + wave);
        var low = top + new Vector2(0f, 15f * scale);
        Raylib.DrawTriangle(top, low, tip, Theme.Yellow);
        Raylib.DrawTriangle(top, tip, low, accent.Lighten(0.15f));
        Raylib.DrawCircleV(top, 3.2f, Theme.Yellow);
    }

    private void DrawTopHud(ChildProfile profile)
    {
        if (Widgets.Button(new Rectangle(20f, 16f, 186f, 56f), "< Arquipélago", Theme.Panel, Theme.Text, fontSize: 19f))
        {
            ReturnToArchipelago();
            return;
        }

        var accent = CardDeckRenderer.GetBiomeAccent(_map.Theme);
        var titlePill = new Rectangle(216f, 16f, 478f, 56f);
        Shapes.DrawCard(titlePill, Theme.Panel.WithAlpha(0.96f), accent, 0.45f, 2.8f, shadow: true);
        var titleRect = DrawIslandMedal(profile, new Vector2(titlePill.X + 30f, titlePill.Y + 28f))
            ? titlePill with { X = titlePill.X + 56f, Width = titlePill.Width - 62f }
            : titlePill;
        Text.DrawInRect(_titleText.For(_world.Name), titleRect, 21f, accent.Darken(0.24f), bold: true);

        // Island star mastery counter
        var earned = 0;
        for (var i = 0; i < _map.Nodes.Count; i++)
            earned += _map.GetBestStars(profile, _map.Nodes[i].Id);

        var starPill = new Rectangle(704f, 16f, 154f, 56f);
        Shapes.DrawCard(starPill, Theme.Panel.WithAlpha(0.96f), Theme.Yellow, 0.45f, 2.5f, shadow: true);
        Shapes.DrawStar(new Vector2(starPill.X + 28f, starPill.Y + 28f), 14f, Theme.Yellow);
        Text.Draw(_starCountText.For((earned, _map.MaxPossibleStars)), starPill.X + 50f, starPill.Y + 15f, 22f, Theme.Text, bold: true);

        // Child-safe quick Narration ON/OFF button
        var vozOn = Services.Speech.Enabled;
        if (Widgets.Button(new Rectangle(868f, 16f, 126f, 56f), vozOn ? "Voz: ON" : "Voz: OFF", vozOn ? Theme.Primary : Theme.Gray, Color.White, fontSize: 17f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ToggleNarration();
        }

        // Adult Settings shortcut protected by Parental Gate (Stage P-02)
        if (Widgets.GearPillButton(new Rectangle(1004f, 16f, 146f, 56f), "Ajustes", Theme.Purple, Color.White, fontSize: 18f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
                Services.Scenes.Go(new SettingsScene(Services, initialTab: 0, returnTo: SettingsReturnTarget.IslandMap, returnWorldId: _worldId))));
            return;
        }

        // Replay voice guidance button
        if (Widgets.SpeakerButton(new Vector2(1214f, 44f), 27f, Services.Speech.IsSpeaking, AmbientTime, accent, muted: !vozOn))
        {
            Services.Sfx.Play(SfxId.Click);
            if (!vozOn) Services.ToggleNarration();
            var sel = _map.TryGetNode(_selectedStageId) ?? _map.StartNode;
            Services.Speech.Speak($"{sel.Title}. {sel.Subtitle}. Clique em Jogar Etapa para começar!", interrupt: true);
        }
    }

    private void DrawBottomStageCard(ChildProfile profile)
    {
        var node = _map.TryGetNode(_selectedStageId) ?? _map.StartNode;
        var accent = CardDeckRenderer.GetBiomeAccent(_map.Theme);
        var stars = _map.GetBestStars(profile, node.Id);

        var cardRect = new Rectangle(84f, 576f, 1112f, 126f);
        var (drawRect, _, _) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
            CardId: _bottomCardId,
            Rect: cardRect,
            Fill: Theme.Panel.WithAlpha(0.98f),
            Border: accent,
            Biome: _map.Theme,
            IsHovered: false,
            IsPressed: false,
            IsSelected: true,
            IsHinted: false,
            IsEliminated: false,
            IsCollectibleFoil: node.Kind is StageNodeKind.Bonus or StageNodeKind.BossGate,
            Alpha: 1f,
            CornerRadiusPx: 22f,
            BorderWidth: 3.5f,
            Time: AmbientTime));

        // Kind badge + Stage title + encouraging subtitle
        var (kindText, kindCol) = node.Kind switch
        {
            StageNodeKind.BossGate => ("PORTÃO MESTRE", Theme.Orange),
            StageNodeKind.Bonus => ("FASE BÔNUS", Theme.Yellow.Darken(0.18f)),
            StageNodeKind.Remediation => ("PONTE DE REFORÇO", Theme.Sea),
            _ => (_stageBadgeText.For(node.Order), accent),
        };

        var badgeRect = new Rectangle(drawRect.X + 26f, drawRect.Y + 18f, 196f, 30f);
        Raylib.DrawRectangleRounded(badgeRect, 0.5f, 6, kindCol.WithAlpha(0.18f));
        Raylib.DrawRectangleRoundedLinesEx(badgeRect, 0.5f, 6, 1.5f, kindCol.WithAlpha(0.65f));
        Text.DrawInRect(kindText, badgeRect, 14f, kindCol.Darken(0.22f), bold: true);

        // 3 large mastery stars next to kind badge
        for (var i = 0; i < 3; i++)
        {
            var lit = i < stars;
            Shapes.DrawStar(
                new Vector2(badgeRect.X + badgeRect.Width + 28f + (i * 32f), badgeRect.Y + 15f),
                13f,
                lit ? Theme.Yellow : Theme.Gray.Lighten(0.15f),
                outlineOnly: !lit);
        }

        // Limita a coluna de texto da etapa a x <= 492 (maxW = 382 px) para nunca tocar a legenda segura em x = 504..890
        const float maxStageTextW = 382f;
        var titleSize = 28f;
        var titleW = Text.Measure(node.Title, titleSize, bold: true).X;
        if (titleW > maxStageTextW)
            titleSize = MathF.Max(18f, titleSize * (maxStageTextW / titleW));

        var subSize = 18f;
        var subW = Text.Measure(node.Subtitle, subSize, bold: false).X;
        if (subW > maxStageTextW)
            subSize = MathF.Max(13.5f, subSize * (maxStageTextW / subW));

        Text.Draw(node.Title, drawRect.X + 26f, drawRect.Y + 54f, titleSize, Theme.Text, bold: true);
        Text.Draw(node.Subtitle, drawRect.X + 26f, drawRect.Y + 88f, subSize, Theme.TextSoft);

        // Big inviting "Jogar Etapa!" CTA
        var playRect = new Rectangle(drawRect.X + drawRect.Width - 294f, drawRect.Y + 22f, 266f, 82f);
        var ctaLabel = _lalaFlight.IsInFlight ? "Voando..." : "Jogar Etapa!";
        if (Widgets.Button(playRect, ctaLabel, Theme.Green, Color.White, fontSize: 27f, enabled: !_lalaFlight.IsInFlight))
        {
            LaunchSelectedStage();
        }
    }

    private static void DrawMiniPadlock(Vector2 center, Color color)
    {
        Raylib.DrawRing(new Vector2(center.X, center.Y - 5f), 4.5f, 7f, 180f, 360f, 10, color);
        Raylib.DrawRectangleRounded(new Rectangle(center.X - 8.5f, center.Y - 4f, 17f, 14f), 0.25f, 4, color);
    }
}
