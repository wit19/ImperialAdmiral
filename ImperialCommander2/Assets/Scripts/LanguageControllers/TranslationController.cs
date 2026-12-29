using System;
using System.Linq;
using UnityEngine;

namespace Saga
{
	public class TranslationController
	{
		private static TranslationController _instance;

		// P94 (T. ruling 29.12., "hart englisch parsen"): the mission rule
		// law of the tactical AI must see the AUTHORED English sentences, not
		// the player's translation - one law for all eleven language stores,
		// no per-language vocabulary arms race. The injection below overwrites
		// ShowTextBox.theText in place and the model has no sourceText slot
		// for it, so this GUID ledger carries the English original across -
		// the same sourceText law the entity/button texts already follow
		// (P34-A1 chokepoints, line ~81/~90). First injection wins: the base
		// mission file is always the English one.
		public static readonly System.Collections.Generic.Dictionary<
			System.Guid, string> EnglishTextBoxTexts =
			new System.Collections.Generic.Dictionary<System.Guid, string>();

		// P95 (T. ruling 29.12.: "warum rettest du bei der Objektzeile
		// nicht auch das Original?"): the objective line reaches the feed
		// as a RUNTIME string (gameVars.currentObjective - written from the
		// ChangeObjective action text or the missionProperties
		// startingObjective), so no GUID is available at the read site.
		// The injection records the translation PAIRS instead: localized
		// string -> authored English. The tactical AI reads its law field
		// from this map (all languages see the same measured English
		// vocabulary - and the pre-P95 English-only keyword lists stop
		// silently missing in non-English games); the localized string
		// stays the display and hero-name-matching channel, untouched.
		public static readonly System.Collections.Generic.Dictionary<
			string, string> EnglishOfLocalizedObjective =
			new System.Collections.Generic.Dictionary<string, string>();

		static void RecordObjectivePair( string localized, string english )
		{
			if ( string.IsNullOrEmpty( localized ) || string.IsNullOrEmpty( english ) )
				return;
			if ( localized == english )
				return;                                     // English mode: nothing to map
			if ( !EnglishOfLocalizedObjective.ContainsKey( localized ) )
				EnglishOfLocalizedObjective[ localized ] = english;   // first wins
		}


		public static TranslationController Instance
		{
			get
			{
				if ( _instance is null )
					_instance = new TranslationController();

				return _instance;
			}
		}

		/// <summary>
		/// Injects the translation into the actual Mission data by matching GUIDs
		/// </summary>
		public void SetMissionTranslation( TranslatedMission translation, Mission mission )
		{
			//inject it into the Mission
			if ( mission != null && translation != null )
			{
				InjectTranslationIntoMission( translation, mission );
				Debug.Log( $"SetMissionTranslation()::Mission translation set: {translation.languageID}" );
			}
			else
			{
				Utils.LogTranslationError( "SetMissionTranslation()::WARNING::mission or translation is null" );
				Debug.Log( "SetMissionTranslation()::WARNING::mission or translation is null" );
			}
		}

		private void InjectTranslationIntoMission( TranslatedMission translation, Mission mission )
		{
			try
			{
				if ( translation != null )
				{
					Debug.Log( "InjectTranslation()::Injecting translation into loaded Mission..." );

					//mission properties
					// P95 pair record: English original before overwrite.
					if ( !string.IsNullOrEmpty( translation.missionProperties.startingObjective ) )
						RecordObjectivePair( translation.missionProperties.startingObjective,
							mission.missionProperties.startingObjective );
					mission.missionProperties.startingObjective = translation.missionProperties.startingObjective;
					mission.missionProperties.missionInfo = translation.missionProperties.missionInfo;
					mission.missionProperties.additionalMissionInfo = translation.missionProperties.additionalMissionInfo;
					mission.missionProperties.missionInfo = translation.missionProperties.missionInfo;
					if ( mission.missionProperties.changeRepositionOverride != null )
						mission.missionProperties.changeRepositionOverride.theText = translation.missionProperties.repositionOverride;

					//initial groups
					for ( int groupIdx = 0; groupIdx < mission.initialDeploymentGroups.Count; groupIdx++ )
					{
						if ( translation.initialGroups.Any( x => x.cardName == mission.initialDeploymentGroups[groupIdx].cardName ) )
						{
							mission.initialDeploymentGroups[groupIdx].customText = translation.initialGroups.First( x => x.cardName == mission.initialDeploymentGroups[groupIdx].cardName ).customInstructions;
						}
					}

					//entities
					translation.mapEntities.ForEach( translatedEntity =>
					{
						var missionEntity = mission.mapEntities.Where( x => x.GUID == translatedEntity.GUID ).FirstOr( null );
						if ( missionEntity != null )
						{
							//main text
							// LANGUAGE-BRIDGE law (card t_1787135b P34-A1, T. 08.11):
							// the authored ORIGINAL survives the injection in sourceText,
							// captured EXACTLY HERE, capture-once (the first overwrite wins;
							// later re-injections keep the original). The TacticalAI
							// producers read ONLY the source fields - one chokepoint covers
							// all shipped languages permanently; the UI keeps reading the
							// translated theText, EN never injects and the producer's
							// fallback reads the identical text.
							if ( string.IsNullOrEmpty( missionEntity.entityProperties.sourceText ) )
								missionEntity.entityProperties.sourceText = missionEntity.entityProperties.theText;
							missionEntity.entityProperties.theText = translatedEntity.mainText;
							//buttons
							missionEntity.entityProperties.buttonActions.ForEach( buttonAction =>
							{
								var translatedButton = translatedEntity.buttonList.Where( x => x.GUID == buttonAction.GUID ).FirstOr( null );
								if ( translatedButton != null )
								{
									if ( string.IsNullOrEmpty( buttonAction.sourceText ) )
										buttonAction.sourceText = buttonAction.buttonText;   // P34-A1 chokepoint
									buttonAction.buttonText = translatedButton.theText;
								}
							} );
						}
					} );

					//events
					translation.events.ForEach( translatedEvent =>
					{
						//find matching Event in the Mission
						var missionEvent = mission.GetAllEvents().Where( x => x.GUID == translatedEvent.GUID ).FirstOr( null );

						if ( missionEvent != null )
						{
							//main text
							if ( string.IsNullOrEmpty( missionEvent.sourceEventText ) )
								missionEvent.sourceEventText = missionEvent.eventText;   // P34-A1 chokepoint
							missionEvent.eventText = translatedEvent.eventText;
							//now check loaded event actions
							foreach ( var translatedEA in translatedEvent.eventActions )
							{
								var missionEA = missionEvent.eventActions.Where( x => x.GUID == translatedEA.GUID ).FirstOr( null );
								if ( missionEA != null )
								{
									switch ( missionEA.eventActionType )
									{
										case EventActionType.M2:
											ModifyMapEntity mme = missionEA as ModifyMapEntity;
											TranslatedModifyMapEntity tmme = translatedEA as TranslatedModifyMapEntity;

											foreach ( var tmod in tmme.translatedEntityProperties )
											{
												var missionmme = mme.entitiesToModify.Where( x => x.GUID == tmod.GUID ).FirstOr( null );
												if ( missionmme != null )
												{
													//text
													if ( string.IsNullOrEmpty( missionmme.entityProperties.sourceText ) )
														missionmme.entityProperties.sourceText = missionmme.entityProperties.theText;   // P34-A1 chokepoint
													missionmme.entityProperties.theText = tmod.theText;
													//buttons
													foreach ( var tbtn in tmod.buttonList )
													{
														var missionmmebtn = missionmme.entityProperties.buttonActions.Where( x => x.GUID == tbtn.GUID ).FirstOr( null );
														if ( missionmmebtn != null )
														{
															if ( string.IsNullOrEmpty( missionmmebtn.sourceText ) )
																missionmmebtn.sourceText = missionmmebtn.buttonText;   // P34-A1 chokepoint
															missionmmebtn.buttonText = tbtn.theText;
														}
													}
												}
											}
											break;

										case EventActionType.D1:
											EnemyDeployment enemyDeployment = missionEA as EnemyDeployment;
											TranslatedEnemyDeployment translatedEnemyDeployment = translatedEA as TranslatedEnemyDeployment;

											enemyDeployment.enemyName = translatedEnemyDeployment.enemyName;
											enemyDeployment.enemyGroupData.customText = translatedEnemyDeployment.customText;
											enemyDeployment.modification = translatedEnemyDeployment.modification;
											enemyDeployment.repositionInstructions = translatedEnemyDeployment.repositionInstructions;
											break;

										case EventActionType.G9:
											InputPrompt inputPrompt = missionEA as InputPrompt;
											TranslatedInputPrompt translatedInputPrompt = translatedEA as TranslatedInputPrompt;

											inputPrompt.theText = translatedInputPrompt.mainText;
											inputPrompt.failText = translatedInputPrompt.failText;
											foreach ( var tItem in translatedInputPrompt.inputList )
											{
												var mItem = inputPrompt.inputList.Where( x => x.GUID == tItem.GUID ).FirstOr( null );
												if ( mItem != null )
												{
													mItem.theText = tItem.theText;
												}
											}
											break;

										case EventActionType.G7:
											ShowTextBox mtb = missionEA as ShowTextBox;
											TranslatedTextBox ttb = translatedEA as TranslatedTextBox;

											// P34-A1/P94 chokepoint: the authored English
											// survives the overwrite in the GUID ledger
											// (first injection wins - base file is English).
											if ( mtb != null && !EnglishTextBoxTexts.ContainsKey( mtb.GUID ) )
												EnglishTextBoxTexts[ mtb.GUID ] = mtb.theText;
											mtb.theText = ttb.tbText;
											break;

										case EventActionType.G2:
											ChangeMissionInfo changeMissionInfo = missionEA as ChangeMissionInfo;
											TranslatedChangeMissionInfo translatedChangeMissionInfo = translatedEA as TranslatedChangeMissionInfo;

											changeMissionInfo.theText = translatedChangeMissionInfo.theText;
											break;

										case EventActionType.G3:
											ChangeObjective changeObjective = missionEA as ChangeObjective;
											TranslatedChangeObjective translatedChangeObjective = translatedEA as TranslatedChangeObjective;

											// P95 pair record: English originals
											// before overwrite (the short line is
											// what OnChangeObjective stores into
											// gameVars.currentObjective; the long
											// line is recorded too - some missions
											// display it first).
											RecordObjectivePair( translatedChangeObjective.shortText,
												changeObjective.theText );
											RecordObjectivePair( translatedChangeObjective.longText,
												changeObjective.longText );
											changeObjective.theText = translatedChangeObjective.shortText;
											changeObjective.longText = translatedChangeObjective.longText;
											break;

										case EventActionType.G6:
											QuestionPrompt questionPrompt = missionEA as QuestionPrompt;
											TranslatedQuestionPrompt translatedQuestionPrompt = translatedEA as TranslatedQuestionPrompt;

											questionPrompt.theText = translatedQuestionPrompt.mainText;
											foreach ( var tItem in translatedQuestionPrompt.buttonList )
											{
												var mBtn = questionPrompt.buttonList.Where( x => x.GUID == tItem.GUID ).FirstOr( null );
												if ( mBtn != null )
												{
													mBtn.buttonText = tItem.theText;
												}
											}
											break;

										case EventActionType.D2:
											AllyDeployment allyDeployment = missionEA as AllyDeployment;
											TranslatedAllyDeployment translatedAllyDeployment = translatedEA as TranslatedAllyDeployment;

											allyDeployment.allyName = translatedAllyDeployment.customName;
											break;

										case EventActionType.GM1:
											ChangeInstructions changeInstructions = missionEA as ChangeInstructions;
											TranslatedChangeGroupInstructions translatedChangeGroupInstructions = translatedEA as TranslatedChangeGroupInstructions;

											changeInstructions.theText = translatedChangeGroupInstructions.newInstructions;
											break;

										case EventActionType.GM4:
											ChangeReposition changeReposition = missionEA as ChangeReposition;
											TranslatedChangeRepositionInstructions translatedChangeRepositionInstructions = translatedEA as TranslatedChangeRepositionInstructions;

											changeReposition.theText = translatedChangeRepositionInstructions.repositionText;
											break;

										case EventActionType.D6:
											CustomEnemyDeployment customEnemyDeployment = missionEA as CustomEnemyDeployment;
											TranslatedCustomEnemyDeployment translatedCustomEnemyDeployment = translatedEA as TranslatedCustomEnemyDeployment;

											customEnemyDeployment.repositionInstructions = translatedCustomEnemyDeployment.repositionInstructions;
											customEnemyDeployment.surges = translatedCustomEnemyDeployment.surges;
											customEnemyDeployment.bonuses = translatedCustomEnemyDeployment.bonuses;
											customEnemyDeployment.keywords = translatedCustomEnemyDeployment.keywords;
											customEnemyDeployment.abilities = translatedCustomEnemyDeployment.abilities;
											customEnemyDeployment.enemyGroupData.customText = translatedCustomEnemyDeployment.customText;
											customEnemyDeployment.enemyGroupData.cardName = translatedCustomEnemyDeployment.cardName;
											break;

										case EventActionType.GM2:
											ChangeTarget changeTarget = missionEA as ChangeTarget;
											TranslatedChangeTarget translatedChangeTarget = translatedEA as TranslatedChangeTarget;

											changeTarget.otherTarget = translatedChangeTarget.otherTarget;
											break;
									}
								}
							}
						}
					} );

					Debug.Log( $"InjectTranslation()::DONE Injecting translation into loaded Mission [{mission.missionProperties.missionName}] / [{DataStore.Language}]" );
				}
				else
				{
					Utils.LogTranslationError( $"InjectTranslation()::translatedMission is null, no translation for this Mission: [{mission.missionProperties.missionName}] / [{DataStore.Language}]" );
					Debug.Log( $"InjectTranslation()::translatedMission is null, no translation for this Mission: [{mission.missionProperties.missionName}] / [{DataStore.Language}]" );
				}
			}
			catch ( Exception e )
			{
				Utils.LogTranslationError( $"InjectTranslationIntoMission()::Error injecting translation into [{mission.missionProperties.missionName}] / [{DataStore.Language}]:\n{e.Message}" );
				Utils.LogWarning( $"InjectTranslationIntoMission()::Error injecting translation into [{mission.missionProperties.missionName}] / [{DataStore.Language}]:\n{e.Message}" );
			}
		}
	}
}
