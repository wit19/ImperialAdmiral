using System;

/// <summary>
/// FORM CARD (print truth: Heart of the Empire, Clawdite Shapeshifter forms).
/// A Form card adds its text box and abilities box to a Deployment card; the
/// deployment card can only gain a Form card whose subname corresponds to the
/// deployment card's name (Consolidated Rules "Form Cards"). Form cards are
/// unique: with several shapeshifters in play only 1 copy of each form may be
/// in play at the same time.
/// Rows live in Languages/&lt;loc&gt;/form_cards.json (De translated, the ten
/// EN mirrors byte-identical, same law as the ui.json mirrors). Machine
/// fields carry EN tokens and are identical across ALL locales - the
/// FormCardsGate goes red on any drift.
/// This hop is the DATA lane only (Stage A: the deployment card shows its
/// printed Shape/Shift abilities again instead of the form union). The
/// runtime form state, the round-start Shift prompt and the AI read-out
/// ride the following hops; until then nothing consumes the rows at play.
/// </summary>
public class FormCard
{
	/// <summary>Machine id, identical in every locale (FORMCLW001..003).</summary>
	public string id;
	/// <summary>Printed form name (display; EN files carry the print words).</summary>
	public string name;
	/// <summary>The printed subname correspondence law: this form belongs to
	/// the deployment card of this (English) name.</summary>
	public string subname;
	/// <summary>Machine belt: the shipped DG ids of that family. Matching
	/// runs on the id here because the session card lane carries the
	/// LANGUAGE name (the OVERWRITE law), never the print name.</summary>
	public string[] matchesIds;
	/// <summary>Display order within the family (Streetrat, Senator, Scout -
	/// the printed box order of the expansion inventory).</summary>
	public int order;
	/// <summary>Printed abilities box of the form card (glyph markup like
	/// the deployment lane: {H} damage, {B} surge, {A} action, {h} power
	/// token).</summary>
	public GroupAbility[] abilities;
	/// <summary>Printed surge bars of the form card.</summary>
	public string[] surges;
	/// <summary>Printed passive value bar (e.g. "+2 Accuracy"); null = the
	/// form carries none.</summary>
	public string accuracyLine;

	// ---- machine fields (EN tokens, byte-identical in every locale) ----
	/// <summary>Flat accuracy modifier the printed value bar stands for
	/// (Scout 2, Senator 1, Streetrat 0).</summary>
	public int accuracyMod;
	/// <summary>Rifleman law: replace 1 red die with 1 blue die when
	/// declaring an attack.</summary>
	public bool swapRedToBlue;
	/// <summary>Fleet law: movement points gained at the start of the
	/// figure's own activation (Streetrat 2).</summary>
	public int moveAtActivation;
	/// <summary>Conspire law: extra yellow dice on the attack pool
	/// (Senator 1; 0 = no Conspire on this form).</summary>
	public int conspireYellowDice;
	/// <summary>Conspire grant cap per attack (3).</summary>
	public int conspireMaxTokens;
	/// <summary>Priority Target law: figures do not block line of sight for
	/// this figure's attacks.</summary>
	public bool losThroughFigures;
}
