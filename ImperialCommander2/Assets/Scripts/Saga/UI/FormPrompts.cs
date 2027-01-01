using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUMAN Shape/Shift prompts (Heart of the Empire shapeshifter). Thomas
/// ruling 01.01.: "Die Gestaltwandlung managed der menschliche Spieler" -
/// the app never picks a form; it asks, remembers and displays.
///
/// Timing (printed rules, verified against the physical card):
///   Shape - "When you are deployed, you may gain 1 Form card" - asked
///           once per freshly deployed shapeshifter group.
///   Shift - "At the start of each round, you may switch your Form card"
///           - asked at IncreaseRound, i.e. BEFORE the round's first
///           activation. Round start (not activation start) is the printed
///           moment AND the technically consistent one: the round plan
///           ranks by damage per round, so the form must be set before the
///           plan is built; the answer invalidates the cached plan
///           (TacticalAIBridge.InvalidateFormPlan) so a late click still
///           lands before the group acts.
///   Round 1 fires Shape only - the Shift net-choice is already answered
///   by the Shape prompt (nothing has happened on the board in between).
///
/// UNIQUEITY law (Consolidated Rules, Form Cards): only one copy of each
/// form may be in play - a form another living group holds is listed but
/// not selectable ("(in use)").
///
/// Mode gate (invariance law): TACTICAL MODE ONLY. With tactical OFF the
/// app plays pre-form legacy bit-identical; the printed Shape/Shift text
/// on the card stays for the human at the table.
///
/// Dialogs are chained one-at-a-time and built at runtime (no scene
/// edits) on the first Canvas found - same no-YAML route as the setup AI
/// badge and the runtime tooltips.
/// </summary>
public static class FormPrompts
{
    class Ask
    {
        public global::DeploymentCard Card;
        public bool IsShift;
    }

    static readonly List<Ask> _queue = new List<Ask>();
    static Ask _active;
    static bool _open;

    // registration hooks fire from several paths per group (DoDeployGroup
    // registers the icon, HandleMultipleMapDeployment runs the visuals) -
    // one prompt per group, dedup on the card.
    static bool AlreadyPending( global::DeploymentCard cd )
    {
        if ( _active != null && _active.Card == cd ) return true;
        foreach ( var a in _queue ) if ( a.Card == cd ) return true;
        return false;
    }

    static Ask DequeueNext()
    {
        while ( _queue.Count > 0 )
        {
            var a = _queue[0];
            _queue.RemoveAt( 0 );
            if ( a.Card != null && a.Card.currentSize > 0 ) return a;
        }
        return null;
    }

    // reader convention (OptionalDeployUi / TacticalAISettingsUnity.Fallback):
    // null-safe uiTacticalAI key access with an EN fallback baked in the
    // reader, so a missing key can never ship a blank dialog.
    static string Get( string v, string fallback ) => string.IsNullOrEmpty( v ) ? fallback : v;
    static UITacticalAI Lx => DataStore.uiLanguage != null ? DataStore.uiLanguage.uiTacticalAI : null;
    static string TShape  => Get( Lx?.formShape,  "{0} is deployed - Shape: which Form card? (Print: you MAY take one.)" );
    static string TShift  => Get( Lx?.formShift,  "Round start - Shift with {0}: choose a new Form card, or keep the current one:" );
    static string TNone   => Get( Lx?.formNone,   "No form" );
    static string TKeep   => Get( Lx?.formKeep,   "Keep current form" );
    static string TActive => Get( Lx?.formActive, "(active)" );
    static string TInUse  => Get( Lx?.formInUse,  "(in use)" );

    /// <summary>True when this deployment card belongs to a form family
    /// (printed subname correspondence, machine matchesIds belt).</summary>
    public static bool ShapeCapable(global::DeploymentCard cd) =>
        cd != null && DataStore.FormCardsFor( cd.id ).Count > 0;

    /// <summary>Shape hook - called by DeploymentManager after every
    /// group-deploy path (popup, override, reinforcement, event deploy).
    /// Self-gating: tactical mode + form family + no form held yet.</summary>
    public static void ShapeOnDeploy( global::DeploymentCard cd )
    {
        if ( !TacticalAI.TacticalAISettings.Enabled ) return;
        if ( !ShapeCapable( cd ) ) return;
        if ( !string.IsNullOrEmpty( cd.activeFormCardId ) ) return;   // holds one already
        if ( AlreadyPending( cd ) ) return;
        _queue.Add( new Ask { Card = cd, IsShift = false } );
        TryDrain();
    }

    /// <summary>Shift hook - SagaController.IncreaseRound, once per round
    /// transition, for every living shapeshifter group.</summary>
    public static void ShiftOnRoundStart()
    {
        if ( !TacticalAI.TacticalAISettings.Enabled ) return;
        var pool = DataStore.deployedEnemies;
        if ( pool == null ) return;
        foreach ( var cd in pool )
        {
            if ( cd == null || cd.isDummy || cd.currentSize <= 0 ) continue;
            if ( !ShapeCapable( cd ) ) continue;
            if ( AlreadyPending( cd ) ) continue;
            _queue.Add( new Ask { Card = cd, IsShift = true } );
        }
        TryDrain();
    }

    static void TryDrain()
    {
        if ( _open ) return;
        var ask = DequeueNext();
        if ( ask == null ) return;
        ShowDialog( ask );
    }

    static void ShowDialog( Ask ask )
    {
        var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
        if ( canvas == null )
        {
            // No UI to ask on: honest skip, the state stays formless/base.
            Debug.Log( $"FORM_STATE::skip(no canvas) {ask.Card.id}" );
            _open = false;
            _active = null;
            TryDrain();
            return;
        }
        _open = true;
        _active = ask;

        string title = string.Format( ask.IsShift ? TShift : TShape, ask.Card.name );
        var family = DataStore.FormCardsFor( ask.Card.id );
        var held = DataStore.FormsHeldByOthers( ask.Card );

        // root: fullscreen dim + centered panel
        var root = new GameObject( "FormPrompt" );
        root.layer = 5;
        root.transform.SetParent( canvas.transform, false );
        var rrt = root.AddComponent<RectTransform>();
        rrt.anchorMin = Vector2.zero; rrt.anchorMax = Vector2.one;
        rrt.offsetMin = Vector2.zero; rrt.offsetMax = Vector2.zero;
        var dim = root.AddComponent<Image>();
        dim.color = new Color( 0f, 0f, 0f, 0.72f );   // swallows map clicks

        var panel = new GameObject( "Panel" );
        panel.layer = 5;
        panel.transform.SetParent( root.transform, false );
        var prt = panel.AddComponent<RectTransform>();
        prt.anchorMin = new Vector2( 0.5f, 0.5f ); prt.anchorMax = new Vector2( 0.5f, 0.5f );
        prt.pivot = new Vector2( 0.5f, 0.5f );
        prt.anchoredPosition = Vector2.zero;
        prt.sizeDelta = new Vector2( 560f, 96f + family.Count * 46f + 58f );
        var pimg = panel.AddComponent<Image>();
        pimg.color = new Color( 0.07f, 0.09f, 0.12f, 0.97f );

        var titleGo = new GameObject( "Title" );
        titleGo.layer = 5;
        titleGo.transform.SetParent( panel.transform, false );
        var trt = titleGo.AddComponent<RectTransform>();
        trt.anchorMin = new Vector2( 0f, 1f ); trt.anchorMax = new Vector2( 1f, 1f );
        trt.pivot = new Vector2( 0.5f, 1f );
        trt.anchoredPosition = new Vector2( 0f, -12f );
        trt.sizeDelta = new Vector2( -24f, 56f );
        var titleT = titleGo.AddComponent<TMPro.TextMeshProUGUI>();
        titleT.font = TMPro.TMP_Settings.defaultFontAsset;
        titleT.text = title;
        titleT.enableWordWrapping = true;
        titleT.overflowMode = TMPro.TextOverflowModes.Ellipsis;
        titleT.fontSize = 17;
        titleT.color = new Color( 1f, 0.79f, 0.24f );

        var active = ask.Card.activeFormCardId ?? "";

        float y = -84f;
        foreach ( var f in family )
        {
            bool inUse = held.Contains( f.id );
            bool isActive = f.id == active;
            MakeButton( panel, ref y,
                isActive ? f.name + " " + TActive
                         : inUse ? f.name + " " + TInUse
                         : f.name,
                enabled: !inUse && !isActive,
                onClick: () => Answer( ask, f.id, root ) );
        }
        // the printed "may": skip keeps/sets no form
        MakeButton( panel, ref y, ask.IsShift ? TKeep : TNone,
                    enabled: true, onClick: () => Answer( ask, "", root ) );
        Debug.Log( $"FORM_STATE::ask {ask.Card.id} active='{active}' family={family.Count}" );
    }

    static void MakeButton( GameObject panel, ref float y, string label,
                             bool enabled, Action onClick )
    {
        var go = new GameObject( "Button " + label );
        go.layer = 5;
        go.transform.SetParent( panel.transform, false );
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2( 0f, 1f ); rt.anchorMax = new Vector2( 1f, 1f );
        rt.pivot = new Vector2( 0.5f, 1f );
        rt.anchoredPosition = new Vector2( 0f, y );
        rt.sizeDelta = new Vector2( -48f, 40f );
        y -= 46f;
        var img = go.AddComponent<Image>();
        img.color = enabled ? new Color( 0f, 0.55f, 0.45f, 0.95f )
                            : new Color( 0.25f, 0.25f, 0.25f, 0.6f );
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.interactable = enabled;
        if ( enabled ) btn.onClick.AddListener( () => onClick() );

        var tgo = new GameObject( "Text (TMP)" );
        tgo.layer = 5;
        tgo.transform.SetParent( go.transform, false );
        var trt = tgo.AddComponent<RectTransform>();
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
        var t = tgo.AddComponent<TMPro.TextMeshProUGUI>();
        t.font = TMPro.TMP_Settings.defaultFontAsset;
        t.text = label;
        t.fontSize = 16;
        t.alignment = TMPro.TextAlignmentOptions.Center;
        t.color = Color.white;
        t.overflowMode = TMPro.TextOverflowModes.Ellipsis;
        t.enableWordWrapping = false;
    }

    static void Answer( Ask ask, string formId, GameObject root )
    {
        try
        {
            ask.Card.activeFormCardId = string.IsNullOrEmpty( formId ) ? "" : formId;
            Debug.Log( $"FORM_STATE::{( ask.IsShift ? "shift" : "shape" )} " +
                       $"{ask.Card.id} '{ask.Card.name}' activeForm='{ask.Card.activeFormCardId}'" );
            // the held form changed -> the cached round plan values are
            // stale; next activation rebuilds deterministically.
            TacticalAI.TacticalAIBridge.InvalidateFormPlan();
            try { DataStore.sagaSessionData?.SaveState(); }
            catch ( Exception e ) { Debug.Log( "FORM_STATE::SaveState failed: " + e.Message ); }
        }
        finally
        {
            if ( root != null ) GameObject.Destroy( root );
            _open = false;
            _active = null;
            TryDrain();
        }
    }
}
