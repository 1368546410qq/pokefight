import type { Move } from 'pokemon-showdown/dist/sim/dex-moves';

function windup(priority: number, power: number) {
  if (priority >= 4) return 0.06;
  if (priority === 3) return 0.15;
  if (priority === 2) return 0.22;
  if (priority === 1) return 0.30;
  if (priority === 0) return power >= 120 ? 0.85 : power >= 80 ? 0.60 : 0.45;
  return priority >= -3 ? (8 - priority * 2) / 10 : (6 - priority * 2) / 10;
}

function wheelScale(accuracy: Move['accuracy']) {
  if (accuracy === true || accuracy === 100) return 1;
  if (accuracy >= 90) return 0.85;
  if (accuracy >= 80) return 0.7;
  if (accuracy >= 70) return 0.55;
  return 0.35;
}

export function fallback(id: string, move: Move) {
  const { pp, priority, accuracy, target, category, flags, basePower } = move;
  const effectivePP = pp === 1 ? 1 : pp * 8 / 5;
  const chargeTimeSec = windup(priority, basePower);
  const status = category === 'Status';
  const field = status && !!(move.weather || move.terrain || move.pseudoWeather || move.sideCondition);
  const spread = ['allAdjacent', 'allAdjacentFoes', 'all'].includes(target);
  const instant = field || ['self', 'allySide', 'allyTeam', 'allies', 'foeSide'].includes(target);
  const contact = !!flags.contact;
  const archetype = field ? 'field_hazard' : status ? 'buff_status' : move.selfSwitch ? 'pivot_switch'
    : spread ? 'aoe_ground' : contact ? (priority > 0 ? 'dash_attack' : 'melee_strike') : 'projectile';
  const autoLock = !instant && !spread && accuracy === true;
  const mode = instant ? 'self_instant' : spread ? 'self_ring' : autoLock ? 'auto_lock_range'
    : contact && priority <= 0 ? 'cone_sector' : 'line_skillshot';
  const targetScope = target === 'allAdjacent' || target === 'all' ? 'all_adjacent'
    : ['allAdjacentFoes', 'foeSide'].includes(target) ? 'all_enemies'
    : ['allySide', 'allyTeam', 'allies'].includes(target) ? 'ally_side'
    : ['self', 'adjacentAlly', 'adjacentAllyOrSelf'].includes(target) ? 'ally_target' : 'single_enemy';
  const accuracyScaleFactor = wheelScale(accuracy);
  const range = instant ? 0 : spread ? 9 : archetype === 'melee_strike' ? 2 : contact ? 7 : 12;
  const groundOnly = ['earthquake', 'bulldoze', 'magnitude', 'fissure'].includes(id);
  const action = field ? 'apply_field' : status ? 'apply_status' : 'apply_damage';
  return {
    id, showdownId: id, effectivePP, cooldownSec: pp === 1 ? 30 : 60 / effectivePP, priority, chargeTimeSec,
    archetype,
    targeting: { mode, autoLock, range, radius: spread ? range * accuracyScaleFactor : accuracyScaleFactor,
      accuracyScaleFactor, scatterRadius: 0 },
    chargeRule: { moveMode: spread ? 'locked' : 'slow_move',
      interruptible: 'interruptible', dodgeCancelBeforeRatio: 0.5 },
    verticality: { hitLayer: groundOnly ? 'ground_only' : 'low_air',
      bonusAgainstStates: [], evadableByJumpPeak: groundOnly },
    doubles: { targetScope, friendlyFire: targetScope === 'all_adjacent' && !status,
      spreadMultiplier: spread && !status ? 0.75 : 1 },
    timeline: [{ atSec: 0, action: 'play_telegraph', shape: mode },
      { atSec: chargeTimeSec, action, contact },
      { atSec: (Math.round(chargeTimeSec * 100) + 25) / 100, action: 'end_recovery' }],
    environmentModifiers: [], vfx: { preset: archetype },
  };
}
