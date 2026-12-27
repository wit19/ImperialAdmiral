using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Saga
{
	public class SagaDeploymentPopup : MonoBehaviour
	{
		public Image fader;
		public CanvasGroup cg;
		public GameObject calmPanel, reinforcePanel, landingPanel, onslaughtPanel;
		public Text depTypeText;
		public TextMeshProUGUI warning;

		//calm
		public TextMeshProUGUI calmText;

		//reinforce
		public ReinforcePrefab topR1, topR2, bottomR1, bottomR2;
		public GameObject topPanel, bottomPanel;//panels
		public TextMeshProUGUI reinforceMessage;

		//landing
		public ReinforcePrefab landing1, landing2;
		public GameObject topLanding, bottomLanding;//panels
		public GameObject landingMessage;
		public TextMeshProUGUI landingMessageText;

		//onslaught
		public ReinforcePrefab on1R1, on1R2, on2R1, on2R2;
		public GameObject topOnslaught, bottomOnslaught;//panels
		public GameObject onR1Group, onR2Group;//containers for reinforcements
		public GameObject depPrefab, depGrid, onslaughtMessage;
		public TextMeshProUGUI onslaughtRWarning, onslaughtDWarning, onslaughtMessageText, onslaughtWarningText;

		List<DeploymentCard> groupsToDeploy;
		Action postAction;
		DeploymentGroupOverride deploymentOverride;
		bool acceptInput = true;
		DeployMode lastMode;//TAC final-round dump: which mode this popup ran
		bool lastManual;//P41e: the manual window's groups are the DM's own
		                //picks - "app proposes, table acts": the refund
		                //guard never second-guesses a human pick.
		Dictionary<DeploymentCard, int> spentBy41e;//P41e fresh-look (MAJOR-1/2):
			//the EXACT threat each paying rail booked per deployed instance
			//(persona swaps bill the REGULAR, override rails may bill 0).
			//The refund guard gets this recorded value - refund == spend
			//holds by construction, the guard never models a cost. A group
			//without a record (rails that bill nothing, e.g. reinforcements)
			//is never refunded: full deploy proceeds.

		//M13c/M13g: tactical optional deployment -> the chosen DP marker is
		//revealed (T. 28.10: the marker IS the placement instruction for
		//the human Imperator at the open screen; deployments are ALWAYS OPEN
		//- exactly like the printed rules, which never hide a deployment).
		bool tacticalOptionalReveal = false;

		//M13c: manual (legacy-mode) optional placement window state.
		GameObject manualPanel;
		TextMeshProUGUI manualHint, manualDpLabel;
		Button manualConfirm;
		List<DeploymentCard> manualCandidates;
		List<DeploymentPoint> manualDps;
		DeploymentCard manualGroup;
		DeploymentPoint manualPickedDp;
		//M13f: true ONLY for the DM-button optional flows (manual window or
		//tactical fuzzy path), driven by the explicit buttonFlow parameter of
		//Show() - NEVER inferred from ovrd. The button passes ovrd NON-null
		//(ImperialPopup.cs) while the event rails pass it null
		//(MissionEventHandler.cs) - an `ovrd == null` predicate as used in
		//M13c was INVERTED against the real callers (QA finding).
		//Event-sourced optional deployments (Aufstellungs-Ereignis,
		//delayOptionalDeployment) are NOT touched: no extra save, no announce -
		//their chain calls NextEventAction itself.
		bool isOptionalFlow = false;

		/// <summary>
		/// M13f: buttonFlow is the CALLER's explicit statement that this Show()
		/// comes from the DM's optional-deployment button (ImperialPopup).
		/// It is never inferred from ovrd: the button passes a NON-null ovrd
		/// while the delayOptionalDeployment event rails omit it entirely
		/// (MissionEventHandler.cs :354/:356/:724/:797 all stay buttonFlow=false
		/// = pre-M13c behaviour, no extra save, no announce).
		/// </summary>
		public void Show( DeployMode mode, bool skipThreatIncrease, bool isOptionalDeployment, Action callback = null, DeploymentGroupOverride ovrd = null, bool manual = false, bool buttonFlow = false )
		{
			InputManager.Instance.PushFocus( gameObject );

			acceptInput = true;
			gameObject.SetActive( true );

			// M6l (Delta-0 law): the persona mission-subsidy grant that used
			// to fire HERE is REMOVED with its gift kind - v2.1 personas
			// grant nothing (Beschluss 11), the call had no effect on the
			// shipped asset and its consumer is gone (see PersonaState).
			fader.color = new Color( 0, 0, 0, 0 );
			//M13c: in the manual placement window the DM must be able to CLICK
			//the map behind the popup - the fader stays visual-only there.
			fader.raycastTarget = !manual;
			fader.DOFade( manual ? .25f : .75f, 1 );//.95
			cg.DOFade( 1, .5f );
			transform.GetChild( 1 ).localScale = new Vector3( .85f, .85f, .85f );
			transform.GetChild( 1 ).DOScale( 1, .5f ).SetEase( Ease.OutExpo );

			calmPanel.SetActive( false );
			reinforcePanel.SetActive( false );
			landingPanel.SetActive( false );
			onslaughtPanel.SetActive( false );

			deploymentOverride = ovrd;
			postAction = callback;
			groupsToDeploy = new List<DeploymentCard>();
			spentBy41e = new Dictionary<DeploymentCard, int>();//P41e refund ledger
			warning.gameObject.SetActive( false );
			//M13c: reset the manual-mode state + marker-reveal flag on every Show.
			tacticalOptionalReveal = isOptionalDeployment && manual == false
				&& TacticalAI.TacticalAIBridge.OptionalDeployPath() == TacticalAI.Core.OptionalDeploy.PathTactical;
			isOptionalFlow = isOptionalDeployment && buttonFlow;//explicit DM-button flow flag, never ovrd-inference (M13f)
			ResetManual();

			//reset reinforce
			topPanel.SetActive( false );
			bottomPanel.SetActive( false );

			//reset landing
			topLanding.SetActive( false );
			bottomLanding.SetActive( false );

			//reset onslaught
			topOnslaught.SetActive( false );
			bottomOnslaught.SetActive( false );
			onR1Group.SetActive( false );
			onR2Group.SetActive( false );
			onslaughtRWarning.gameObject.SetActive( false );
			onslaughtDWarning.gameObject.SetActive( false );

			lastMode = mode;//TAC final-round dump
			lastManual = manual;//P41e: refund guard reads this at the trigger
			switch ( mode )
			{
				case DeployMode.Calm:
					calmPanel.SetActive( true );
					depTypeText.text = DataStore.uiLanguage.uiMainApp.deployModeCalm;
					calmText.text = DataStore.uiLanguage.uiMainApp.calmMessageUC;
					HandleCalm();
					break;
				case DeployMode.Reinforcements:
					reinforcePanel.SetActive( true );
					depTypeText.text = DataStore.uiLanguage.uiMainApp.deployModeReinforcements;
					reinforceMessage.text = DataStore.uiLanguage.uiMainApp.threatIncreasedUC;
					HandleReinforcements();
					break;
				case DeployMode.Landing:
					landingPanel.SetActive( true );
					depTypeText.text = DataStore.uiLanguage.uiMainApp.deployModeLanding;
					landingMessageText.text = DataStore.uiLanguage.uiMainApp.threatIncreasedUC;
					if ( isOptionalDeployment )
						depTypeText.text = DataStore.uiLanguage.uiSetup.deploymentHeading;
					if ( manual )
						HandleManual( ovrd );
					else
						HandleLanding( skipThreatIncrease, isOptionalDeployment );
					break;
				case DeployMode.Onslaught:
					onslaughtPanel.SetActive( true );
					depTypeText.text = DataStore.uiLanguage.uiMainApp.deployModeOnslaught;
					onslaughtMessageText.text = DataStore.uiLanguage.uiMainApp.threatIncreasedUC;
					onslaughtRWarning.text = DataStore.uiLanguage.uiMainApp.reinforceWarningUC;
					onslaughtDWarning.text = DataStore.uiLanguage.uiMainApp.deploymentWarningUC;
					onslaughtWarningText.text = DataStore.uiLanguage.uiMainApp.reinforceWarningUC;
					HandleOnslaught( skipThreatIncrease );
					break;
			}

			DataStore.sagaSessionData.missionLogger.LogEvent( MissionLogType.DeploymentEvent, depTypeText.text );
		}

		public void OnClose()
		{
			if ( !acceptInput )
				return;
			acceptInput = false;

			FindObjectOfType<Sound>().PlaySound( FX.Click );
			cg.DOFade( 0, .2f );
			transform.GetChild( 1 ).DOScale( .85f, .5f ).SetEase( Ease.OutExpo );
			fader.DOFade( 0, .5f ).OnComplete( () =>
			{
				//M13c: restore the modal default for the next Show()
				fader.raycastTarget = true;
				//M13f: closing the window - CONFIRM or ABORT (CLOSE button /
				//space) - now also tears down the manual picker: DP markers
				//off, map hook released, strip destroyed. QA corpus 'Marker
				//verschwindet nach Aufstellungsphase wieder' holds for the
				//abort path too; before this, markers stayed lit until the
				//next Show()/ResetManual.
				ResetManual();
				//destroy onslaught group icons
				foreach ( Transform tf in depGrid.transform )
					Destroy( tf.gameObject );
				gameObject.SetActive( false );

				//M13f: the tactical announce runs as the deploy-COMPLETION
				//callback, not beside it: the per-card deploy TextBox (and
				//the Active-branch highlight around it, DeploymentManager.cs
				//:311 on / :320 off) must finish first, and only then is
				//every card's actually-used DP recorded. The event rails are
				//untouched: isOptionalFlow=false -> afterDeploy ==
				//postAction, byte-for-byte the pre-M13c wiring.
				Action afterDeploy = postAction;
				if ( isOptionalFlow && tacticalOptionalReveal && groupsToDeploy.Count > 0 )
				{
					var prev = postAction;
					afterDeploy = () =>
					{
						AnnounceTacticalLandings();
						prev?.Invoke();
					};
				}

				//TAC threat economy (T. 06.11): FINAL-ROUND DUMP. Threat
				//that survives the last round of the mission is dead value -
				//Player-32 showed the empire saving instead of buying while
				//the rebels ran out the clock. In the mission's last
				//deployment round every group the strict budget still
				//affords MUST be bought, so after this popup's groups are
				//deployed a fresh, ordinary Landing popup chains in - open
				//screen, Imperator places each group at the table. Not for
				//Onslaught (that mode already loops until nothing affords).
				//A chained popup re-enters this same check, so the chain
				//runs until the strict budget affords nothing; every link
				//removes a card from the hand AND bills its threat, so it
				//terminates with the hand or the account, never beyond.
				bool dumpChained41e = false;
				if ( lastMode != DeployMode.Onslaught && FinalRoundThreatDump() )
				{
					dumpChained41e = true;
					var prevDump = afterDeploy;
					afterDeploy = () =>
					{
						Debug.Log( "SagaDeploymentPopup()::FINAL-ROUND THREAT DUMP: threat must not rot - extra Landing" );
						Show( DeployMode.Landing, true, true, prevDump );
					};
				}

				//P41e (card t_1f93d98d; spec 4-D3-C2 decision 2, 9.3-4): the
				//ONE deploy-trigger point asks the bridge's refund guard for
				//every held group. A Massive whose USEFUL-DP set is EMPTY
				//when the facts moved indoors (outdoor DPs, mission progress
				//indoors) does NOT deploy to idleness: the trigger does not
				//fire for it (no spawn anywhere), the attack-point spend is
				//refunded to the axis budget and the card returns to the hand
				//(T. 09.11: refund, not hold - no zombie purchases), all
				//inside the bridge helper (forensic [dp-massive] refund line,
				//the ONE ModifyThreat(+) of the law). Human picks (manual
				//window) and legacy missions are excluded - the table's call
				//and the untouched legacy stay as they were. The buy ranking
				//re-runs on the refunded budget: the FINAL-ROUND-DUMP chain
				//law mirrors it (a follow-up Landing window re-enters the
				//mode's own ranking). Terminates: the buy gates never re-buy
				//the refunded USELESS card, so no further window can refund
				//it again.
				int refunded41e = 0;
				{
					var keep41e = new List<DeploymentCard>( groupsToDeploy.Count );
					foreach ( var g41e in groupsToDeploy )
					{
						//P41e fresh-look (MAJOR-1/2): the guard gets the EXACT
						//bill this window's rail booked (refund ledger) - a
						//persona-swapped instance or a zero-bill override rail
						//can never make refund != spend. A group without a
						//record (rails that bill nothing, e.g. reinforcements)
						//is never refunded: it deploys as before.
						int ap41e;
						if ( spentBy41e.TryGetValue( g41e, out ap41e ) &&
							TacticalAI.TacticalAIBridge.TryRefundUselessMassive( g41e, lastManual, ap41e ) )
							refunded41e++;
						else
							keep41e.Add( g41e );
					}
					if ( refunded41e > 0 )
					{
						groupsToDeploy.Clear();
						groupsToDeploy.AddRange( keep41e );
					}
				}
				if ( refunded41e > 0 && lastMode != DeployMode.Onslaught && !dumpChained41e )
				{
					var prevRefund = afterDeploy;
					afterDeploy = () =>
					{
						Debug.Log( "SagaDeploymentPopup()::P41e REFUND CHAIN: refunded threat re-enters the buy ranking - extra Landing" );
						Show( DeployMode.Landing, true, true, prevRefund );
					};
				}

				//update/deploy groups
				if ( groupsToDeploy.Count > 0 )
				{
					if ( deploymentOverride == null )
						FindObjectOfType<DeploymentManager>().DeployGroupList( groupsToDeploy, false, afterDeploy );
					else
						FindObjectOfType<DeploymentManager>().DeployGroupListWithOverride( groupsToDeploy, deploymentOverride, afterDeploy );
				}
				else
				{
					afterDeploy?.Invoke();
				}
				FindObjectOfType<DeploymentManager>().UpdateGroups();

				//M13c/M13f: the DM-button optional flows (manual window +
				//tactical fuzzy path) persist the mission state right after
				//the logical deploy (DoDeployGroup runs synchronously inside
				//the DeployGroupList* calls above). GroupDeployment log lines
				//are written by DeploymentManager on deploy; the placement
				//announcement is chained to afterDeploy.
				if ( isOptionalFlow )
					DataStore.sagaSessionData.SaveState();
				isOptionalFlow = false;

				//save state
				//DataStore.sagaSessionData.SaveSession( "Session" );
			} );
		}

		/// <summary>
		/// TAC threat economy (T. 06.11, window widened T. 12.12): true when
		/// this popup is a LAST EFFECTIVE procurement window of a
		/// round-limited mission AND the strict budget still affords a group
		/// from hand. "Last effective" = the purchase made here still lands
		/// in a round that is played: the popup at the end of round N feeds
		/// round N+1, so the window arms at round == roundLimit - 1 (that
		/// purchase arrives in the final round) AND stays armed at
		/// round == roundLimit (Bespin-type missions, where the final round
		/// still opens a real DM popup - the 06.11 law keeps its shape).
		/// Lothal1 playtest 12.12: that mission ends by EVENT, the final
		/// round never opens the popup, so a round == roundLimit window was
		/// unreachable and the threat rotted through the mission end
		/// ("Sparen in der letzten Runde ist sinnlos"). A last round only
		/// exists when the user enforces the limit (roundLimitToggle
		/// on/dangerous - the same toggle the DM gain-doubling reads in
		/// the mode handlers, though the doubling is the stricter branch:
		/// the dump arms at 1 or 2, the doubling only at 2); toggle OFF
		/// means endless rounds, no round is "last", nothing may
		/// be dumped.
		/// </summary>
		bool FinalRoundThreatDump()
		{
			//MODE GATE (T. 06.11 standing rule): the dump is TAC threat
			//economy - Legacy never chained extra Landings, so with the mode
			//off this must always answer false.
			if ( !TacticalAI.TacticalAIBridge.TacticalMissionActive() ) return false;
			if ( PlayerPrefs.GetInt( "roundLimitToggle" ) == 0 ) return false;
			var gv = DataStore.sagaSessionData.gameVars;
			//Window law (T. 12.12): the popup of round N spends for round
			//N+1 - arming one round later would spend for a round that is
			//never played. A roundLimit of 1 arms its only popup (round 1)
			//exactly as the 06.11 law did - no behavior change there.
			if ( gv.roundLimit == -1 || gv.round + 1 < gv.roundLimit ) return false;
			return DataStore.GetFuzzyDeployable( gv.currentThreat ) != null;
		}

		public void HandleCalm()
		{
			/*
			Threat +Threat Level
			No deployment
	DM +2
			*/
			int threatGain = DataStore.sagaSessionData.setupOptions.threatLevel;
			int depMod = 2;
			// P85 (T. ruling 27.12.): tactical fixed round income = +threat
			// level, printed rules only. No danger-mode doubling, no
			// deployment-modifier drift (the roll never runs there, so the
			// modifier must never move either). Legacy stays as it was.
			bool tac85 = TacticalAI.TacticalAIBridge.TacticalMissionActive();
			if ( !tac85 && Utils.IsRoundLimitReachedWithSetting( 2 ) )
			{
				Debug.Log( "HandleCalm()::Danger Mode, Threat Gain*2 and Modifier+2" );
				threatGain *= 2;
				depMod += 2;
			}
			DataStore.sagaSessionData.ModifyThreat( threatGain );
			if ( !tac85 )
				DataStore.sagaSessionData.UpdateDeploymentModifier( depMod );
		}

		void HandleReinforcements()
		{
			/*
			Threat +Threat Level
			Reinforce up to 2 groups
			DM +1
			*/
			int threatGain = DataStore.sagaSessionData.setupOptions.threatLevel;
			int depMod = 1;
			// P85: tactical fixed round income (see HandleCalm) - printed
			// rules only, no danger doubling, no modifier drift.
			bool tac85 = TacticalAI.TacticalAIBridge.TacticalMissionActive();
			if ( !tac85 && Utils.IsRoundLimitReachedWithSetting( 2 ) )
			{
				threatGain *= 2;
				depMod += 2;
			}

			DataStore.sagaSessionData.ModifyThreat( threatGain );
			if ( !tac85 )
				DataStore.sagaSessionData.UpdateDeploymentModifier( depMod );

			// P33-H5 (T. 08.11, CONCEPT_drohungsbudget Sec.2 Stufe 2):
			// the Beschaffungs-Ranking replaces the strict reinforce-then-buy
			// sequence ONLY while battle-zone facts exist. Without facts (or
			// mode off, or any error inside the head) the sequence below runs
			// VERBATIM - bit-identical to every earlier build (Null-Law +
			// Mode-Gate). The head only ORDERS legal actions; every bill and
			// legality law below resp. in the runner stays the table law.
			List<TacticalAI.TacticalAIBridge.ProcurementPick> ranked;
			bool hadCandidates;
			if ( TacticalAI.TacticalAIBridge.TryRankProcurement( out ranked, out hadCandidates,
			                                                     true, FinalRoundThreatDump() ) )
			{
				RunRankedReinforcements( ranked, hadCandidates );
				return;
			}

			DeploymentCard r1 = DataStore.GetReinforcement( DataStore.sagaSessionData.gameVars.currentThreat );
			if ( r1 != null )
			{
				topPanel.SetActive( true );
				topR1.Init( r1 );
				topR2.Init( r1, 1 );
				r1.currentSize += 1;
				//Reinforce reset: the returning figure gets a fresh start - clear
				//one >=health damage tracker slot (see DeploymentCard).
				r1.ResetWoundTrackersForReinforcement( 1 );
				//update threat just spent
				DataStore.sagaSessionData.ModifyThreat( -TacticalAI.PersonaState.CostFor( r1, r1.rcost ) );
				//Debug.Log( "new size R1:" + r1.currentSize );
			}

			DeploymentCard r2 = DataStore.GetReinforcement( DataStore.sagaSessionData.gameVars.currentThreat );
			if ( r2 != null )
			{
				bottomPanel.SetActive( true );
				bottomR1.Init( r2 );
				bottomR2.Init( r2, 1 );
				r2.currentSize += 1;
				//update threat just spent
				DataStore.sagaSessionData.ModifyThreat( -TacticalAI.PersonaState.CostFor( r2, r2.rcost ) );
				//Debug.Log( "new size R2:" + r2.currentSize );
			}

			if ( r1 == null && r2 == null && TacticalAI.TacticalAIBridge.TacticalMissionActive() )
			{
				//TAC threat economy (T. 06.11): FAIL-OPEN rule. The
				//Reinforcements mode used to END with a "nothing to
				//reinforce" warning while affordable groups sat unbought in
				//the hand and the threat rotted on the account. Now the mode
				//falls open: with no reinforcement target the threat buys
				//NEW groups instead (max 2, the same strict landing budget
				//and the same override cost law as HandleLanding). Only if
				//that also finds nothing does the warning show.
				//MODE GATE (T. 06.11 standing rule): fails open ONLY in
				//Tactical missions - Legacy ends with the warning as before.
				DeploymentCard f1 = DataStore.GetFuzzyDeployable( DataStore.sagaSessionData.gameVars.currentThreat );
				if ( f1 != null )
				{
					Debug.Log( "HandleReinforcements()::FAIL-OPEN: nothing to reinforce - buying new group instead" );
					var f1Deploy = TacticalAI.PersonaState.SwapDeployCandidate( f1 );
					f1Deploy.ResetWoundTracker();
					// P33-H1 (Player-33 screenshot): a fallback purchase LANDS new
					// figures - that is a LANDING, not an upgrade. Present it with
					// the landing title/layout (existing keys, no new text) and
					// render into the landing slots. The old path activated the
					// Reinforcements topPanel but only Init'd topR1: the second
					// thumb kept the prefab placeholder ('enemy name enemy name'
					// + genericEnemy art). PresentFallbackAsLanding() hides both
					// upgrade containers BEFORE anything becomes visible.
					PresentFallbackAsLanding();
					topLanding.SetActive( true );
					landing1.Init( f1Deploy, 3 );//full size card, as in Landing
					groupsToDeploy.Add( f1Deploy );
					DataStore.deploymentHand.Remove( f1 );
					DataStore.deploymentHand.Remove( f1Deploy );
					if ( deploymentOverride != null )
					{
						if ( deploymentOverride.useThreat )
							DataStore.sagaSessionData.ModifyThreat( -(Mathf.Clamp( DataStore.DeployCost( f1, false ) + deploymentOverride.threatCost, 0, 100 )) );
					}
					else
						DataStore.sagaSessionData.ModifyThreat( -DataStore.DeployCost( f1, false ) );
				}

				DeploymentCard f2 = DataStore.GetFuzzyDeployable( DataStore.sagaSessionData.gameVars.currentThreat );
				if ( f2 != null )
				{
					var f2Deploy = TacticalAI.PersonaState.SwapDeployCandidate( f2 );
					f2Deploy.ResetWoundTracker();
					// P33-H1: see f1 - landing presentation, landing slot.
					PresentFallbackAsLanding();
					bottomLanding.SetActive( true );
					landing2.Init( f2Deploy, 3 );//full size card, as in Landing
					groupsToDeploy.Add( f2Deploy );
					DataStore.deploymentHand.Remove( f2 );
					DataStore.deploymentHand.Remove( f2Deploy );
					if ( deploymentOverride != null )
					{
						if ( deploymentOverride.useThreat )
							DataStore.sagaSessionData.ModifyThreat( -(Mathf.Clamp( DataStore.DeployCost( f2, false ) + deploymentOverride.threatCost, 0, 100 )) );
					}
					else
						DataStore.sagaSessionData.ModifyThreat( -DataStore.DeployCost( f2, false ) );
				}
			}

			if ( r1 == null && r2 == null && groupsToDeploy.Count == 0 )
			{
				warning.gameObject.SetActive( true );
				warning.text = DataStore.uiLanguage.uiMainApp.reinforceWarningUC;
			}
		}

		// P33-H1 (Player-33): presentation law for the FAIL-OPEN fallback in
		// HandleReinforcements. That branch BUYS NEW GROUPS - a landing - so
		// the popup must wear the landing outfit: title and 'threat increased'
		// bar use exactly the keys DeployMode.Landing already uses (no new
		// text), the landing slots render the bought cards, and the upgrade
		// optic is removed. Both upgrade containers are hidden HERE, before
		// anything becomes visible: their second ReinforcePrefab thumbs are
		// never Init'd on this path, and ReinforcePrefab.Init does not touch
		// the thumb's own active state - an exposed uninitialized thumb shows
		// the prefab placeholder text + genericEnemy art (the screenshot).
		// Only the containers are toggled (Show() re-activates them per mode,
		// so the hiding is presentation-local); thumb GameObjects are never.
		// landingMessage is active-by-default inside Landing, so its text AND
		// state are set explicitly - threat did increase (HandleReinforcements
		// granted its threat gain before the fallback ran).
		void PresentFallbackAsLanding()
		{
			topPanel.SetActive( false );
			bottomPanel.SetActive( false );
			reinforcePanel.SetActive( false );
			depTypeText.text = DataStore.uiLanguage.uiMainApp.deployModeLanding;
			landingMessageText.text = DataStore.uiLanguage.uiMainApp.threatIncreasedUC;
			landingMessage.SetActive( true );
			landingPanel.SetActive( true );
		}

		// P86 (T. ruling 27.12., playtest 27.12.: "Mache das Beschaffungspopup
		// dynamisch statt auf 2 Plätze limitiert"): the ranked lane no longer
		// cuts at two actions - and the fixed top/bottom slots cannot SHOW
		// three, so a longer run moves whole onto the Onslaught SCROLL grid
		// (depGrid + depPrefab - the app's existing dynamic-row mechanic,
		// HandleOnslaught uses it for "deploy as many as possible"): one row
		// per action, unlimited, scrollable, rows .8 like every other grid
		// row. Runs of two or fewer keep the familiar fixed slots exactly as
		// playtested; legacy never enters the ranked lane at all (Null-Law,
		// the TryRankProcurement gate). The popup's completion path already
		// destroys the grid rows (the Onslaught icon sweep) and the Show()
		// entry resets the panels - the grid borrows a lifecycle that
		// exists.
		void AddProcurementGridRow( DeploymentCard show, int add )
		{
			if ( !bottomOnslaught.activeSelf )
			{
				topPanel.SetActive( false );
				bottomPanel.SetActive( false );
				reinforcePanel.SetActive( false );
				landingPanel.SetActive( false );
				topLanding.SetActive( false );
				bottomLanding.SetActive( false );
				onslaughtPanel.SetActive( true );
				bottomOnslaught.SetActive( true );
			}
			var go = Instantiate( depPrefab, depGrid.transform );
			go.GetComponent<ReinforcePrefab>().Init( show, add );
			go.transform.localScale = new Vector3( .8f, .8f, .8f );
		}

		// ------------------------------------------------------------ P33-H5

		/// <summary>
		/// P33-H5 (T. 08.11, CONCEPT_drohungsbudget Sec.2 Stufe 2): execute
		/// the ranked round-end actions of the Reinforcements popup. The
		/// legality laws stay untouched; the P33 max-2 cap is REPLACED
		/// (P86, T. 27.12.): every pick runs the SAME legality the strict
		/// sequence reads against the budget its predecessors left (the
		/// first action's bill makes a later one unaffordable - then it is
		/// skipped, exactly like the strict second pick). All bills are verbatim copies of the strict branches
		/// (rcost/DeployCost/override laws UNANTASTBAR). Presentation law
		/// (P33-H1 extended): ANY bought group makes the popup wear the
		/// landing outfit - a pure reinforcement run keeps the native slots
		/// with the +1 upgrade thumb exactly as the strict sequence renders
		/// them; a mixed run puts both actions into the landing slots (the
		/// reinforced veteran shows its +1 thumb via Init(card, 1) - the
		/// same optic the native slots print, P33-H7 follow-up; the BUDGET
		/// log line names every action). Empty run and
		/// no candidates => the ordinary warning. Empty run WITH candidates =>
		/// the Spar-Regel held everything back ON PURPOSE: no warning, the
		/// threat is kept for the next round (Player-33 deficit 2 "kein
		/// Horizont" - the money is an investment, not waste).
		/// The ranked path applies the documented reinforce law consistently:
		/// EVERY returning figure clears one >=health damage slot (the strict
		/// Reinforcements branch does this for its first slot only - that
		/// asymmetry is a Legacy quirk; Onslaught and the printed law reset
		/// per returning figure, and the ranked path follows the law).
		/// </summary>
		void RunRankedReinforcements( List<TacticalAI.TacticalAIBridge.ProcurementPick> picks,
		                              bool hadCandidates )
		{
			var gv = DataStore.sagaSessionData.gameVars;
			var run = new List<TacticalAI.TacticalAIBridge.ProcurementPick>();
			if ( picks != null )
			{
				// P86 (T. ruling 27.12.: "Mache das Beschaffungspopup
				// dynamisch statt auf 2 Plätze limitiert"): the cap of 2 is
				// GONE in the ranked lane - what the planner ranked as
				// worth buying gets executed. That makes the legality
				// check SEQUENTIAL for real: the old line tested every
				// pick against the UNSPENT threat (the 2-cap had quietly
				// made that harmless; uncapped it would overspend). Each
				// pick is now tested against the budget its predecessors
				// left, using the SAME arithmetic the execution loop bills
				// - sim and bill cannot diverge. A card never reinforces
				// more often than it lost figures.
				int budget = gv.currentThreat;
				var reinforced = new Dictionary<string, int>();
				foreach ( var p in picks )
				{
					if ( p == null || p.Card == null ) continue;
					if ( p.IsBuy )
					{
						int cost = DataStore.DeployCost( p.Card, false );
						if ( DataStore.deploymentHand != null
							&& DataStore.deploymentHand.Contains( p.Card )
							&& cost <= budget )
						{ run.Add( p ); budget -= cost; }
					}
					else
					{
						var ovrd = gv.GetDeploymentOverride( p.Card.id );
						int again = 0;
						if ( p.Card.id != null ) reinforced.TryGetValue( p.Card.id, out again );
						if ( p.Card.rcost >= 0
							&& p.Card.currentSize + again < p.Card.size
							&& Mathf.Max( 1, p.Card.rcost ) <= budget
							&& ( ovrd == null || ovrd.canReinforce ) )
						{
							run.Add( p );
							budget -= Mathf.Max( 0, TacticalAI.PersonaState.CostFor( p.Card, p.Card.rcost ) );
							if ( p.Card.id != null ) reinforced[p.Card.id] = again + 1;
						}
					}
				}
			}
			// P86: more than two actions do not fit the fixed top/bottom
			// slots - the whole procurement rides the Onslaught scroll
			// grid instead (one row per action, no cap). Two or fewer
			// keep the familiar fixed slots exactly as playtested.
			bool gridMode = run.Count > 2;

			bool anyBuy = false;
			foreach ( var p in run )
				if ( p.IsBuy ) { anyBuy = true; break; }
			// P86: the P33-H1 presentation law ("any bought group makes the
			// popup wear the landing outfit") rides the grid too - the
			// outfit's panels stay hidden there, its TITLE is the visible
			// half of the law.
			if ( gridMode && anyBuy )
				depTypeText.text = DataStore.uiLanguage.uiMainApp.deployModeLanding;

			int landingSlot = 0, reinforceSlot = 0;
			foreach ( var p in run )
			{
				if ( p.IsBuy )
				{
					//the FAIL-OPEN law verbatim: swap candidate, fresh wound
					//reset, landing slot full size, hand removal (regular +
					//consumed elite), the same override billing branch.
					var deploy = TacticalAI.PersonaState.SwapDeployCandidate( p.Card );
					deploy.ResetWoundTracker();
					if ( gridMode ) AddProcurementGridRow( deploy, 3 );
					else
					{
					PresentFallbackAsLanding();
					if ( landingSlot == 0 ) { topLanding.SetActive( true ); landing1.Init( deploy, 3 ); }
					else { bottomLanding.SetActive( true ); landing2.Init( deploy, 3 ); }
					landingSlot++;
					}
					groupsToDeploy.Add( deploy );
					DataStore.deploymentHand.Remove( p.Card );
					DataStore.deploymentHand.Remove( deploy );
					if ( deploymentOverride != null )
					{
						if ( deploymentOverride.useThreat )
						{
							//P41e refund ledger: record the EXACT bill this
							//rail booked on the deployed instance.
							int bill41e = Mathf.Clamp( DataStore.DeployCost( p.Card, false ) + deploymentOverride.threatCost, 0, 100 );
							DataStore.sagaSessionData.ModifyThreat( -bill41e );
							spentBy41e[ deploy ] = bill41e;
						}
						else spentBy41e[ deploy ] = 0;//override window without threat consumption: nothing to refund
					}
					else
					{
						int bill41e = DataStore.DeployCost( p.Card, false );
						DataStore.sagaSessionData.ModifyThreat( -bill41e );
						spentBy41e[ deploy ] = bill41e;
					}
				}
				else
				{
					if ( gridMode )
						//P86 grid row: the reinforced veteran shows its +1
						//thumb exactly like the panel path below (canon
						//order kept: increment happens AFTER the render).
						AddProcurementGridRow( p.Card, 1 );
					else if ( anyBuy )
					{
						//mixed run: the landing gear carries both actions
						PresentFallbackAsLanding();
						// P33-H7 follow-up (H7 finding 2, card t_f7bec904):
						// the reinforced veteran shows the +1 thumb (Init
						// add=1) - the SAME optic the native upgrade slots
						// print (topR2/bottomR2.Init( card, 1 )). Before
						// this the veteran landed plain while the BUDGET
						// line named the reinforcement - presentation
						// asymmetry, no rule effect. The increment below
						// still happens AFTER Init (canon order).
						if ( landingSlot == 0 ) { topLanding.SetActive( true ); landing1.Init( p.Card, 1 ); }
						else { bottomLanding.SetActive( true ); landing2.Init( p.Card, 1 ); }
						landingSlot++;
					}
					else if ( reinforceSlot == 0 )
					{
						topPanel.SetActive( true );
						topR1.Init( p.Card );
						topR2.Init( p.Card, 1 );
					}
					else
					{
						bottomPanel.SetActive( true );
						bottomR1.Init( p.Card );
						bottomR2.Init( p.Card, 1 );
					}
					reinforceSlot++;
					p.Card.currentSize += 1;
					//the returning figure gets a fresh start (see doc header)
					p.Card.ResetWoundTrackersForReinforcement( 1 );
					DataStore.sagaSessionData.ModifyThreat( -TacticalAI.PersonaState.CostFor( p.Card, p.Card.rcost ) );
				}
			}

			if ( run.Count == 0 && !hadCandidates )
			{
				warning.gameObject.SetActive( true );
				warning.text = DataStore.uiLanguage.uiMainApp.reinforceWarningUC;
			}
		}

		/// <summary>P33-H5: execute the ranked Landings (ordinary round-end
		/// Landing popup only). Same re-check, no cap (P86); the bills mirror
		/// the strict d1/d2 branches (deploymentOverride is null by the
		/// caller's gate - the override branch is kept for safety). Empty run
		/// WITHOUT candidates => the ordinary deployment warning; empty run
		/// WITH candidates => everything was spared on purpose: no warning,
		/// the threat is kept.</summary>
		void RunRankedLandings( List<TacticalAI.TacticalAIBridge.ProcurementPick> picks,
		                        bool hadCandidates )
		{
			var gv = DataStore.sagaSessionData.gameVars;
			// P86 (T. ruling 27.12.): the max-2 landing cap is GONE in the
			// ranked lane. The execution loop is already sequential (its
			// live threat check runs between the bills), so it needs no
			// re-modelling - only the PRESENTATION decision: a pre-scan
			// with the same sequential arithmetic says whether more than
			// two rows will show; if so, everything rides the scroll grid.
			int planned = 0, simBudget = gv.currentThreat;
			if ( picks != null )
				foreach ( var p in picks )
				{
					if ( p == null || p.Card == null || !p.IsBuy ) continue;
					if ( DataStore.deploymentHand == null
						|| !DataStore.deploymentHand.Contains( p.Card ) ) continue;
					int cost = DataStore.DeployCost( p.Card, false );
					if ( cost > simBudget ) continue;
					planned++; simBudget -= cost;
				}
			bool gridMode = planned > 2;
			int slot = 0;
			if ( picks != null )
				foreach ( var p in picks )
				{
					if ( p == null || p.Card == null || !p.IsBuy ) continue;
					if ( DataStore.deploymentHand == null
						|| !DataStore.deploymentHand.Contains( p.Card ) ) continue;
					if ( DataStore.DeployCost( p.Card, false ) > gv.currentThreat ) continue;
					var deploy = TacticalAI.PersonaState.SwapDeployCandidate( p.Card );
					deploy.ResetWoundTracker();
					if ( gridMode ) AddProcurementGridRow( deploy, 3 );
					else
					{
					if ( slot == 0 ) { topLanding.SetActive( true ); landing1.Init( deploy, 3 ); }
					else { bottomLanding.SetActive( true ); landing2.Init( deploy, 3 ); }
					}
					slot++;
					groupsToDeploy.Add( deploy );
					DataStore.deploymentHand.Remove( p.Card );
					DataStore.deploymentHand.Remove( deploy );
					if ( deploymentOverride != null )
					{
						if ( deploymentOverride.useThreat )
						{
							int bill41e = Mathf.Clamp( DataStore.DeployCost( p.Card, false ) + deploymentOverride.threatCost, 0, 100 );
							DataStore.sagaSessionData.ModifyThreat( -bill41e );
							spentBy41e[ deploy ] = bill41e;
						}
						else spentBy41e[ deploy ] = 0;//override window without threat consumption: nothing to refund
					}
					else
					{
						int bill41e = TacticalAI.PersonaState.CostFor( p.Card, p.Card.cost );
						DataStore.sagaSessionData.ModifyThreat( -bill41e );
						spentBy41e[ deploy ] = bill41e;
					}
				}

			if ( slot == 0 && !hadCandidates )
			{
				warning.gameObject.SetActive( true );
				warning.text = DataStore.uiLanguage.uiMainApp.deploymentWarningUC;
			}
		}

		public void HandleLanding( bool skipThreatIncrease, bool isOptionalDeployment )
		{
			/*
			Threat +Threat Level +1
			Deploy up to 2 new groups
			“Fuzzy deployment” (see below)
			DM +1
			*/
			if ( isOptionalDeployment || skipThreatIncrease )
				landingMessage.SetActive( false );
			else// if ( !skipThreatIncrease )
			{
				// P85: tactical never reaches this branch (the mode roll is
				// gated in SagaController.DoDeployment); the uniform law for
				// completeness - fixed +threat level, no bonuses, no drift.
				bool tac85 = TacticalAI.TacticalAIBridge.TacticalMissionActive();
				int threatGain = DataStore.sagaSessionData.setupOptions.threatLevel
				                 + ( tac85 ? 0 : 1 );
				int depMod = 1;
				if ( !tac85 && Utils.IsRoundLimitReachedWithSetting( 2 ) )
				{
					Debug.Log( "HandleLanding()::Danger Mode, Threat Gain*2 and Modifier+2" );
					threatGain *= 2;
					depMod += 2;
				}

				DataStore.sagaSessionData.ModifyThreat( threatGain );
				if ( !tac85 )
					DataStore.sagaSessionData.UpdateDeploymentModifier( depMod );
				landingMessage.SetActive( true );
			}

			// P33-H5: the ranked Landing path - ONLY for the ordinary round-end
			// popup. Override-costed flows (deploymentOverride != null) and the
			// event-rails/button optional deployments keep the strict greedy
			// line VERBATIM, and so does the FINAL-ROUND DUMP chain (its popup
			// arrives isOptionalDeployment=true): the dump window must dump,
			// never spare. Null-Law + Mode-Gate as in HandleReinforcements.
			List<TacticalAI.TacticalAIBridge.ProcurementPick> rankedLanding;
			bool hadLandingCandidates;
			if ( deploymentOverride == null && !isOptionalDeployment
				&& TacticalAI.TacticalAIBridge.TryRankProcurement( out rankedLanding,
				                                                   out hadLandingCandidates,
				                                                   false, FinalRoundThreatDump() ) )
			{
				RunRankedLandings( rankedLanding, hadLandingCandidates );
				return;
			}

			DeploymentCard d1 = DataStore.GetFuzzyDeployable( DataStore.sagaSessionData.gameVars.currentThreat );
			if ( d1 != null )
			{
				// M6b persona elite_swap (CONCEPT_personas_v2 v2.1 Sec.1.1):
				// the persona deploys its printed elite INSTEAD of this
				// regular. The ledger books at selection time (the second
				// landing can never draw the consumed elite card) and the
				// elite leaves the hand with the regular. Every cost line
				// below keeps reading d1: the threat stays booked at the
				// REGULAR's printed cost (Delta-0). Unmet budget/name-cap/
				// board/hand law or any error -> plain regular, no crash.
				var d1Deploy = TacticalAI.PersonaState.SwapDeployCandidate( d1 );
				d1Deploy.ResetWoundTracker();
				topLanding.SetActive( true );
				landing1.Init( d1Deploy, 3 );//make sure it shows full size
				groupsToDeploy.Add( d1Deploy );
				//remove it from dep hand (regular + consumed elite)
				DataStore.deploymentHand.Remove( d1 );
				DataStore.deploymentHand.Remove( d1Deploy );
				//if this is an optional deployment event action, check for cost
				if ( deploymentOverride != null )
				{
					if ( deploymentOverride.useThreat )
					{
						// Personas (M2): the persona discount rides the PRINTED
						// cost, the event modifier is added on top (public math,
						// PersonaState.CostFor - printed value stays untouched).
						int bill41e = Mathf.Clamp( TacticalAI.PersonaState.CostFor( d1, d1.cost ) + deploymentOverride.threatCost, 0, 100 );
						DataStore.sagaSessionData.ModifyThreat( -bill41e );
						spentBy41e[ d1Deploy ] = bill41e;
					}
					else spentBy41e[ d1Deploy ] = 0;//override window without threat consumption
				}
				else//update threat just spent
				{
					int bill41e = TacticalAI.PersonaState.CostFor( d1, d1.cost );
					DataStore.sagaSessionData.ModifyThreat( -bill41e );
					spentBy41e[ d1Deploy ] = bill41e;
				}
			}

			DeploymentCard d2 = DataStore.GetFuzzyDeployable( DataStore.sagaSessionData.gameVars.currentThreat );
			if ( d2 != null )
			{
				// M6b persona elite_swap (see d1 above): elite instead of
				// regular, booked at the regular's printed cost.
				var d2Deploy = TacticalAI.PersonaState.SwapDeployCandidate( d2 );
				d2Deploy.ResetWoundTracker();
				bottomLanding.SetActive( true );
				landing2.Init( d2Deploy, 3 );//make sure it shows full size
				groupsToDeploy.Add( d2Deploy );
				//remove it from dep hand (regular + consumed elite)
				DataStore.deploymentHand.Remove( d2 );
				DataStore.deploymentHand.Remove( d2Deploy );
				//if this is an optional deployment event action, check for cost
				if ( deploymentOverride != null )
				{
					if ( deploymentOverride.useThreat )
					{
						// Personas (M2): discount on the printed cost (see d1).
						int bill41e = Mathf.Clamp( TacticalAI.PersonaState.CostFor( d2, d2.cost ) + deploymentOverride.threatCost, 0, 100 );
						DataStore.sagaSessionData.ModifyThreat( -bill41e );
						spentBy41e[ d2Deploy ] = bill41e;
					}
					else spentBy41e[ d2Deploy ] = 0;//override window without threat consumption
				}
				else//update threat just spent
				{
					int bill41e = TacticalAI.PersonaState.CostFor( d2, d2.cost );
					DataStore.sagaSessionData.ModifyThreat( -bill41e );
					spentBy41e[ d2Deploy ] = bill41e;
				}
			}

			if ( d1 == null && d2 == null )
			{
				warning.gameObject.SetActive( true );
				warning.text = DataStore.uiLanguage.uiMainApp.deploymentWarningUC;
			}
		}

		public void HandleOnslaught( bool skipThreatIncrease )
		{
			/*
			Threat +Threat Level +2
			Reinforce up to 2 groups (cost decreased by 1, to a
			minimum of 1)
			Deploy as many new groups as possible, decreased cost:
			Tier I: no change
			Tier II: cost -1
			Tier III: cost -2
			“Fuzzy deployment” (see below)
			DM = -2
			*/

			if ( skipThreatIncrease )
				onslaughtMessage.SetActive( false );
			else
			{
				// P85: uniform tactical law (see HandleCalm) - the mode roll
				// never reaches this handler in tactical missions.
				bool tac85 = TacticalAI.TacticalAIBridge.TacticalMissionActive();
				int threatGain = DataStore.sagaSessionData.setupOptions.threatLevel
				                 + ( tac85 ? 0 : 2 );
				if ( !tac85 && Utils.IsRoundLimitReachedWithSetting( 2 ) )
				{
					Debug.Log( "HandleOnslaught()::Danger Mode, Threat Gain*2" );
					threatGain *= 2;
				}

				DataStore.sagaSessionData.ModifyThreat( threatGain );
				onslaughtMessage.SetActive( true );
			}

			//set deployment modifier to -2, regardless of skipThreatIncrease
			//(P85: not in tactical - the modifier does not exist there; a DM
			// deployment-event rail must not resurrect it on the ledger)
			if ( !TacticalAI.TacticalAIBridge.TacticalMissionActive() )
				DataStore.sagaSessionData.SetDeploymentModifier( -2 );

			DeploymentCard r1 = DataStore.GetReinforcement( DataStore.sagaSessionData.gameVars.currentThreat, true );
			if ( r1 != null )
			{
				topOnslaught.SetActive( true );
				onR1Group.SetActive( true );
				on1R1.Init( r1 );
				on1R2.Init( r1, 1 );
				r1.currentSize += 1;
				//Reinforce reset: same rule as HandleReinforcements - the returning
				//figure clears one >=health damage tracker slot.
				r1.ResetWoundTrackersForReinforcement( 1 );
				// Personas (M2): persona discount FIRST, then the printed
				// onslaught reduction (-1, floored at 1) - both public.
				DataStore.sagaSessionData.ModifyThreat( -(Mathf.Max( 1, TacticalAI.PersonaState.CostFor( r1, r1.rcost ) - 1 )) );
			}

			DeploymentCard r2 = DataStore.GetReinforcement( DataStore.sagaSessionData.gameVars.currentThreat, true );
			if ( r2 != null )
			{
				onR2Group.SetActive( true );
				on2R1.Init( r2 );
				on2R2.Init( r2, 1 );
				r2.currentSize += 1;
				//Reinforce reset: same rule as r1 - the returning figure clears
				//one >=health damage tracker slot.
				r2.ResetWoundTrackersForReinforcement( 1 );
				// Personas (M2): see r1.
				DataStore.sagaSessionData.ModifyThreat( -(Mathf.Max( 1, TacticalAI.PersonaState.CostFor( r2, r2.rcost ) - 1 )) );
			}

			if ( r1 == null && r2 == null )
			{
				onslaughtRWarning.gameObject.SetActive( true );
			}

			DeploymentCard dep;
			do
			{
				dep = DataStore.GetFuzzyDeployable( DataStore.sagaSessionData.gameVars.currentThreat, true );
				if ( dep != null )
				{
					// M6b persona elite_swap (see landing above): elite
					// instead of regular. The tier/cost lines below keep
					// reading dep - the REGULAR's printed values (Delta-0).
					var depDeploy = TacticalAI.PersonaState.SwapDeployCandidate( dep );
					depDeploy.currentSize = depDeploy.size;
					//P-landung law, onslaught branch (T. 29.11., Player-43.log
					//CORE16: Suchtrooper, r1 defeated with [5,0,0], bought
					//back in the r4 onslaught landed r5 WITH the old damage;
					//same symptom reported for the JABBA16 re-lands). Every
					//other landing path (f1/f2, fallback, ranked, legacy
					//d1/d2, manual) carries this line; the onslaught do-loop
					//was the only one missing it. A bought-back group lands
					//at FULL health - the wounds stay with the defeat.
					depDeploy.ResetWoundTracker();
					bottomOnslaught.SetActive( true );
					var go = Instantiate( depPrefab, depGrid.transform );
					go.GetComponent<ReinforcePrefab>().Init( depDeploy );
					go.transform.localScale = new Vector3( .8f, .8f, .8f );
					groupsToDeploy.Add( depDeploy );
					//remove it from dep hand (regular + consumed elite)
					DataStore.deploymentHand.Remove( dep );
					DataStore.deploymentHand.Remove( depDeploy );
					//TAC threat economy (T. 06.11): the bill reads the
					//SAME law the affordability check used -
					//DataStore.DeployCost (persona discount first, printed
					//onslaught reductions second, floored at 0). Check and
					//bill can no longer diverge (the old lines ignored the
					//persona discount entirely here).
					int bill41e = DataStore.DeployCost( dep, true );
					DataStore.sagaSessionData.ModifyThreat( -bill41e );
					spentBy41e[ depDeploy ] = bill41e;//P41e: onslaught bills no override branch
				}
			}
			while ( dep != null );

			if ( depGrid.transform.childCount == 0 )
			{
				onslaughtDWarning.gameObject.SetActive( true );
			}
		}

		// ---------------------------------------------------------------- M13c

		/// <summary>
		/// M13f Scope B (reworked after QA): tactical-mode optional deployment
		/// announcement, run as the deploy-completion callback. The DP named
		/// here is the DP the deploy ACTUALLY used, recorded by
		/// DeploymentManager.LastActiveDeploymentPoint on its ovrd.Active
		/// deploy path (DeploymentManager.cs:303-328) - NOT a fresh
		/// GetActiveDeploymentPoint re-roll: in the deterministic bridge case
		/// (MapEntityManager.cs:526-528) a re-roll repeats the same pick, but
		/// the legacy RNG fallback (MapEntityManager.cs:530) could otherwise
		/// name a DIFFERENT DP than the one deployed to. One DP truth, no
		/// second pick. The pulsing marker (ShowDeploymentPoints,
		/// MapEntityManager.cs:491) is lit for exactly the duration of each
		/// announce TextBox - on when the line opens, off when it closes -
		/// sequentially, one TextBox at a time. Since M13g EVERY deployment -
		/// optional or not - shows its DP highlight: the ovrd==null branch in
		/// DeploymentManager runs the legacy reveal (highlight + camera)
		/// VERBATIM; deployments are always open (T. 28.10).
		/// </summary>
		void AnnounceTacticalLandings()
		{
			var scm = FindObjectOfType<SagaController>();
			if ( scm == null ) return;
			var dm = FindObjectOfType<DeploymentManager>();
			var lines = new List<string>();
			var dps = new List<Guid>();
			foreach ( var card in groupsToDeploy )
			{
				//the DP the deploy really used; the resolver call below is
				//only a defensive fallback for paths that recorded nothing.
				Guid dp = dm != null ? dm.LastActiveDeploymentPoint( card.id ) : Guid.Empty;
				if ( dp == Guid.Empty )
					dp = scm.mapEntityManager.GetActiveDeploymentPoint( card );
				string dpName = dp == Guid.Empty ? "" : (scm.mapEntityManager.GetEntity( dp )?.name ?? "");
				string line = TacticalAI.Core.OptionalDeploy.AnnounceLine(
					OptionalDeployUi.AnnounceFormat, card.name, dpName );
				if ( string.IsNullOrEmpty( line ) ) continue;
				lines.Add( line );
				dps.Add( dp );
			}
			AnnounceStep( scm, lines, dps, 0 );
		}

		void AnnounceStep( SagaController scm, List<string> lines, List<Guid> dps, int index )
		{
			if ( index >= lines.Count )
				return;
			var em = FindObjectOfType<SagaEventManager>();
			if ( em == null )
				return;
			Guid dp = dps[index];
			if ( dp != Guid.Empty )
				scm.mapEntityManager.ShowDeploymentPoints( new[] { dp }, true );
			em.ShowTextBox( lines[index], () =>
			{
				if ( dp != Guid.Empty )
					scm.mapEntityManager.ShowDeploymentPoints( new[] { dp }, false );
				AnnounceStep( scm, lines, dps, index + 1 );
			} );
		}

		/// <summary>
		/// M13c Scope C: the revived manual placement window for legacy-mode
		/// campaigns (T. 28.10). Compact strip (the map must stay visible
		/// and clickable - no dark fader): pick a group, the valid DPs of the
		/// card light up via the existing highlight mechanism, click one, pay
		/// the printed cost on confirm. Built at runtime exactly like the
		/// established tacai badges/panels (new GameObject + Button + TMP),
		/// so no scene edit is needed.
		/// </summary>
		void HandleManual( DeploymentGroupOverride ovrd )
		{
			landingPanel.SetActive( false );//the strip replaces the fuzzy landing panel
			//the shared `warning` label is a sibling of the panels, not a child
			//of Landing - it stays usable for both manual failure states

			//fuzzy candidate pool for the DM button = deployment hand (first,
			//printed-cost groups) + manual deploy list, minus deployed - the
			//same pools the legacy popup already treats as deployable now.
			var deployedIds = new List<string>();
			foreach ( var d in DataStore.deployedEnemies ) deployedIds.Add( d.id );
			var handIds = new List<string>();
			foreach ( var c in DataStore.deploymentHand ) handIds.Add( c.id );
			var manualIds = new List<string>();
			foreach ( var c in DataStore.manualDeploymentList ) manualIds.Add( c.id );
			var ids = TacticalAI.Core.OptionalDeploy.CandidateIds( handIds, manualIds, deployedIds );

			manualCandidates = new List<DeploymentCard>();
			foreach ( var id in ids )
			{
				var card = DataStore.deploymentHand.GetDeploymentCard( id )
					?? DataStore.manualDeploymentList.GetDeploymentCard( id );
				if ( card != null ) manualCandidates.Add( card );
			}

			//strip background (blocks stray clicks, unlike the full-screen fader)
			manualPanel = new GameObject( "OptionalDeployStrip", typeof( RectTransform ) );
			manualPanel.transform.SetParent( transform, false );
			var pRect = (RectTransform)manualPanel.transform;
			pRect.anchorMin = new Vector2( .5f, .5f );
			pRect.anchorMax = new Vector2( .5f, .5f );
			pRect.sizeDelta = new Vector2( 660, 580 );
			pRect.anchoredPosition = new Vector2( 0, -40 );
			var bg = manualPanel.AddComponent<Image>();
			bg.color = new Color( .04f, .04f, .06f, .95f );

			MakeLabel( manualPanel.transform, "OptionalDeployHeading", OptionalDeployUi.Title.ToUpperInvariant(),
				26, new Vector2( 0, 258 ), new Vector2( 620, 40 ), true );
			manualHint = MakeLabel( manualPanel.transform, "OptionalDeployHint", OptionalDeployUi.PickGroup,
				20, new Vector2( 0, 214 ), new Vector2( 620, 34 ), false );

			//scrollable group list
			var svGo = new GameObject( "OptionalDeployScroll", typeof( RectTransform ),
				typeof( ScrollRect ), typeof( Image ), typeof( RectMask2D ) );
			svGo.transform.SetParent( manualPanel.transform, false );
			var svRect = (RectTransform)svGo.transform;
			svRect.anchorMin = new Vector2( .5f, .5f );
			svRect.anchorMax = new Vector2( .5f, .5f );
			svRect.sizeDelta = new Vector2( 620, 340 );
			svRect.anchoredPosition = new Vector2( 0, 24 );
			svGo.GetComponent<Image>().color = new Color( 1, 1, 1, .04f );
			var scroll = svGo.GetComponent<ScrollRect>();
			scroll.horizontal = false;

			var viewGo = new GameObject( "Viewport", typeof( RectTransform ), typeof( RectMask2D ) );
			viewGo.transform.SetParent( svGo.transform, false );
			var viewRect = (RectTransform)viewGo.transform;
			viewRect.anchorMin = Vector2.zero;
			viewRect.anchorMax = Vector2.one;
			viewRect.sizeDelta = Vector2.zero;

			var contentGo = new GameObject( "Content", typeof( RectTransform ), typeof( VerticalLayoutGroup ) );
			contentGo.transform.SetParent( viewGo.transform, false );
			var cRect = (RectTransform)contentGo.transform;
			cRect.anchorMin = new Vector2( 0, 1 );
			cRect.anchorMax = new Vector2( 0, 1 );
			cRect.pivot = new Vector2( .5f, 1 );
			cRect.sizeDelta = new Vector2( 610, 0 );
			var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
			vlg.spacing = 6;
			vlg.childControlHeight = true;
			vlg.childControlWidth = true;
			vlg.childForceExpandWidth = true;
			contentGo.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			scroll.viewport = viewRect;
			scroll.content = cRect;

			if ( manualCandidates.Count == 0 )
			{
				ShowWarning( OptionalDeployUi.NoGroups );
			}
			else
			{
				foreach ( var card in manualCandidates )
				{
					var row = MakeButton( contentGo.transform, card.name,
						string.Format( OptionalDeployUi.CostFormat,
							DataStore.uiLanguage.uiMainApp.depCostUC,
							TacticalAI.Core.OptionalDeploy.DisplayedCost( card.cost ) ) );
					row.GetComponent<Button>().onClick.AddListener( () => OnManualGroupPicked( card ) );
				}
			}

			manualDpLabel = MakeLabel( manualPanel.transform, "OptionalDeployDp", "",
				20, new Vector2( 0, -162 ), new Vector2( 620, 34 ), false );

			manualConfirm = MakeButton( manualPanel.transform, DataStore.uiLanguage.uiMainApp.deploy, "" );
			var cRect2 = (RectTransform)manualConfirm.transform;
			cRect2.sizeDelta = new Vector2( 300, 48 );
			manualConfirm.onClick.AddListener( ConfirmManual );

			var closeBtn = MakeButton( manualPanel.transform, DataStore.uiLanguage.uiMainApp.close, "" );
			var clRect = (RectTransform)closeBtn.transform;
			clRect.sizeDelta = new Vector2( 300, 48 );
			closeBtn.onClick.AddListener( OnClose );

			//both buttons at the strip bottom, side by side
			cRect2.anchoredPosition = new Vector2( -155, -240 );
			clRect.anchoredPosition = new Vector2( 155, -240 );
			manualConfirm.interactable = false;
		}

		TextMeshProUGUI MakeLabel( Transform parent, string name, string text, int size, Vector2 pos, Vector2 sizeDelta, bool bold )
		{
			var go = new GameObject( name, typeof( RectTransform ) );
			go.transform.SetParent( parent, false );
			var r = (RectTransform)go.transform;
			r.anchorMin = new Vector2( .5f, .5f );
			r.anchorMax = new Vector2( .5f, .5f );
			r.sizeDelta = sizeDelta;
			r.anchoredPosition = pos;
			var t = go.AddComponent<TextMeshProUGUI>();
			t.text = text;
			t.fontSize = size;
			t.alignment = TextAlignmentOptions.Center;
			t.color = Color.white;
			t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
			return t;
		}

		Button MakeButton( Transform parent, string line1, string line2 )
		{
			var go = new GameObject( "OptionalDeployButton", typeof( RectTransform ), typeof( Image ), typeof( Button ) );
			go.transform.SetParent( parent, false );
			var r = (RectTransform)go.transform;
			r.sizeDelta = new Vector2( 590, 44 );
			go.GetComponent<Image>().color = new Color( .18f, .22f, .30f, .96f );
			var lbl = MakeLabel( go.transform, "Text (TMP)", string.IsNullOrEmpty( line2 ) ? line1 : $"{line1}\n<size=70%>{line2}</size>",
				20, Vector2.zero, new Vector2( 580, 42 ), false );
			lbl.enableWordWrapping = true;
			lbl.overflowMode = TextOverflowModes.Ellipsis;
			return go.GetComponent<Button>();
		}

		void ShowWarning( string msg )
		{
			warning.gameObject.SetActive( true );
			warning.text = msg;
		}

		void OnManualGroupPicked( DeploymentCard card )
		{
			if ( !acceptInput ) return;
			ClearManualMarkers();
			manualGroup = card;
			manualPickedDp = null;
			manualConfirm.interactable = false;
			manualDpLabel.text = "";
			warning.gameObject.SetActive( false );

			manualDps = new List<DeploymentPoint>();
			var valid = FindObjectOfType<SagaController>().mapEntityManager.GetValidDeploymentPoints( card );
			foreach ( var e in valid )
			{
				var dp = e as DeploymentPoint;
				if ( dp != null ) manualDps.Add( dp );
			}
			if ( manualDps.Count == 0 )
			{
				//existing warning key, reused verbatim (Scope C)
				ShowWarning( DataStore.uiLanguage.sagaMainApp.noDPWarningUC );
				manualHint.text = OptionalDeployUi.PickGroup;
				return;
			}
			//valid DPs light up = exactly what the DM may click, for exactly
			//as long as this picking phase lasts
			FindObjectOfType<SagaController>().mapEntityManager.ShowDeploymentPoints(
				System.Linq.Enumerable.Select( manualDps, d => d.GUID ), true );
			var mem = FindObjectOfType<SagaController>().mapEntityManager;
			mem.OnDeploymentPointPicked = OnManualDpPicked;
			manualHint.text = OptionalDeployUi.PickDp;
		}

		void OnManualDpPicked( DeploymentPoint dp )
		{
			if ( !acceptInput || dp == null || manualGroup == null ) return;
			//still-valid check: only DPs from the filtered list may confirm
			if ( manualDps == null || !manualDps.Contains( dp ) ) return;
			manualPickedDp = dp;
			manualDpLabel.text = string.Format( OptionalDeployUi.DpFormat, dp.name ?? "" );
			manualConfirm.interactable = TacticalAI.Core.OptionalDeploy.CanConfirmManual(
				manualGroup.id, manualGroup.cost, true, true );
			FindObjectOfType<Sound>().PlaySound( FX.Click );
		}

		void ConfirmManual()
		{
			if ( !acceptInput ) return;
			if ( manualGroup == null || manualPickedDp == null ) return;
			//Core confirm law (pinned): group + printed cost + picked, valid DP
			if ( !TacticalAI.Core.OptionalDeploy.CanConfirmManual(
				manualGroup.id, manualGroup.cost, true, manualDps.Contains( manualPickedDp ) ) )
				return;

			int spend = TacticalAI.Core.OptionalDeploy.ThreatSpend( manualGroup.cost,
				deploymentOverride != null ? deploymentOverride.threatCost : 0 );
			Debug.Log( $"M13c manual optional deploy::{manualGroup.name} @ {manualPickedDp.name}::threat -{spend}" );

			//pay the printed cost (EnemyDeployment cost law)
			DataStore.sagaSessionData.ModifyThreat( -spend );
			// M6b persona elite_swap: elite instead of the picked regular,
			// spend above already booked at manualGroup.cost (Delta-0).
			var mDeploy = TacticalAI.PersonaState.SwapDeployCandidate( manualGroup );
			mDeploy.ResetWoundTracker();
			DataStore.deploymentHand.Remove( manualGroup );
			DataStore.deploymentHand.Remove( mDeploy );

			//specific-DP override, passed inline (like the event-sourced
			//RandomDeployment path) - no permanent override registered
			deploymentOverride = new DeploymentGroupOverride( "" );
			deploymentOverride.deploymentPoint = DeploymentSpot.Specific;
			deploymentOverride.specificDeploymentPoint = manualPickedDp.GUID;
			deploymentOverride.pointList.Clear();
			deploymentOverride.pointList.Add( new DPData { GUID = manualPickedDp.GUID } );
			groupsToDeploy.Add( mDeploy );   // M6b: the swapped card deploys
			OnClose();
		}

		void ClearManualMarkers()
		{
			var scm = FindObjectOfType<SagaController>();
			if ( scm != null && manualDps != null && manualDps.Count > 0 )
				scm.mapEntityManager.ShowDeploymentPoints(
					System.Linq.Enumerable.Select( manualDps, d => d.GUID ), false );
		}

		void ResetManual()
		{
			ClearManualMarkers();
			var mem = FindObjectOfType<SagaController>()?.mapEntityManager;
			if ( mem != null ) mem.OnDeploymentPointPicked = null;
			manualGroup = null;
			manualPickedDp = null;
			manualDps = null;
			manualCandidates = null;
			manualHint = null;
			manualDpLabel = null;
			manualConfirm = null;
			if ( manualPanel != null ) Destroy( manualPanel );
			manualPanel = null;
		}

		private void Update()
		{
			if ( Input.GetKeyDown( KeyCode.Space ) )
				OnClose();
		}
	}
}
