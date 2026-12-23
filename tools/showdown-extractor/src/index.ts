import { mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { resolve, join } from 'node:path';
import Ajv from 'ajv';
import { Dex, toID } from 'pokemon-showdown';
import { fallback } from './fallback';

const data = resolve(__dirname, '../../../data');
const check = process.argv.includes('--check');
const ajv = new Ajv({ strict: true });
const schema = (name: string) => ajv.compile(JSON.parse(readFileSync(join(data, 'schemas', name + '.schema.json'), 'utf8')));
ajv.addSchema(JSON.parse(readFileSync(join(data, 'schemas/move-realtime.schema.json'), 'utf8')), 'move-realtime.schema.json');
const validatePatch = schema('custom-move');
const official = (x: {isNonstandard: string | null}) => !['CAP', 'Custom'].includes(x.isNonstandard ?? '');
const byId = (a: {id: string}, b: {id: string}) => a.id < b.id ? -1 : a.id > b.id ? 1 : 0;
const basic = (x: {id: string, num: number, name: string, shortDesc: string, desc: string}) =>
  ({ id: x.id, num: x.num, name: x.name, description: x.shortDesc || x.desc || '' });

const pokedex = Dex.species.all().filter(official).map(s => ({
  id: s.id, num: s.num, name: s.name, baseSpecies: toID(s.baseSpecies), forme: s.forme,
  gmaxMove: s.canGigantamax ? toID(s.canGigantamax) : undefined,
  gmaxForm: s.canGigantamax ? toID((s.id.startsWith('alcremie') ? 'alcremie' : s.id) + 'gmax') : undefined,
  cannotDynamax: s.cannotDynamax || undefined,
  tier: s.tier || undefined,
  doublesTier: s.doublesTier || undefined,
  types: s.types, baseStats: s.baseStats, weightKg: s.weightkg, prevo: toID(s.prevo),
  abilities: Object.fromEntries(Object.entries(s.abilities).map(([slot, name]) => [slot, toID(name)])),
  learnset: [...new Set(Dex.species.getFullLearnset(s.id).flatMap(pool => Object.keys(pool.learnset)))].sort(),
}));
const natures = Dex.natures.all().map(n => ({ id: n.id, name: n.name, plus: n.plus ?? null, minus: n.minus ?? null }));
const abilities = Dex.abilities.all().filter(official).map(basic);
const items = Dex.items.all().filter(official).map(i => ({
  ...basic(i), isBerry: !!i.isBerry,
  zType: i.zMoveType, zFrom: i.zMoveFrom && toID(i.zMoveFrom),
  zUsers: i.zMoveFrom ? i.itemUser?.map(toID) : undefined,
  zMove: i.zMove ? Dex.moves.all().find(m => m.isZ === i.id)?.id : undefined,
  megaStone: i.megaStone && Object.fromEntries(Object.entries(i.megaStone).map(([from, to]) => [toID(from), toID(to)])),
}));
// Rows are attacks. Showdown stores the effectiveness code on the defender.
const types = Dex.types.names().filter(t => t !== 'Stellar').sort();
const typeChart = Object.fromEntries(types.map(attack => [attack, Object.fromEntries(types.map(defense => {
  const code = Dex.types.get(defense).damageTaken[attack];
  return [defense, [1, 2, 0.5, 0][code]];
}))]));

// Dex.moves.all() collapses the IDs of the sixteen typed Hidden Power variants.
const moves = Object.keys(Dex.data.Moves).sort().map(id => ({ id, move: Dex.moves.get(id) }))
  .filter(({ move }) => official(move));
const base = moves.map(({ id, move: m }) => ({
  ...basic(m), id, description: m.shortDesc || m.desc || Dex.moves.get(m.id).shortDesc || '',
  type: m.type, category: m.category, basePower: m.basePower, basePP: m.pp,
  accuracy: m.accuracy, priority: m.priority, target: m.target, flags: Object.keys(m.flags).sort(),
  effects: { status: m.status, volatileStatus: m.volatileStatus, boosts: m.boosts, self: m.self,
    secondaries: m.secondaries, weather: m.weather, terrain: m.terrain, sideCondition: m.sideCondition,
    selfSwitch: m.selfSwitch, forceSwitch: m.forceSwitch, isZ: m.isZ, isMax: m.isMax },
}));
const upgrades = moves.filter(({ move: m }) => !m.isZ && !m.isMax).map(({ id, move: m }) => ({
  id, zPower: m.zMove?.basePower, maxPower: m.maxMove?.basePower,
  zBoost: m.zMove?.boost, zEffect: m.zMove?.effect,
}));
const realtime = moves.map(({ id, move }) => fallback(id, move));
const custom = join(data, 'custom_moves');
const edited = new Set<string>();
for (const file of readdirSync(custom).filter(f => f.endsWith('.json')).sort()) {
  const patch = JSON.parse(readFileSync(join(custom, file), 'utf8').replace(/^\uFEFF/, ''));
  if (!validatePatch(patch)) throw new Error(file + ': ' + ajv.errorsText(validatePatch.errors));
  const { id, showdownId } = patch as { id: string, showdownId?: string };
  if (edited.has(id) || !realtime.some(m => m.id === id) || (showdownId && showdownId !== id)) {
    throw new Error(file + ': duplicate or unknown move ' + id);
  }
  edited.add(id);
}

const tables = { pokedex, natures, abilities, items, type_chart: typeChart, moves_base: base, move_upgrades: upgrades, moves_realtime_fallback: realtime };
const validate = schema('catalog');
if (!validate(tables)) throw new Error(ajv.errorsText(validate.errors));
const output = join(data, 'generated');
if (!check) mkdirSync(output, { recursive: true });
for (const [name, rows] of Object.entries(tables)) {
  const path = join(output, name + '.json');
  const text = Array.isArray(rows)
    ? '[\n' + rows.sort(byId).map(x => '  ' + JSON.stringify(x)).join(',\n') + '\n]\n'
    : JSON.stringify(rows, null, 2) + '\n';
  if (check) {
    if (readFileSync(path, 'utf8').replaceAll('\r\n', '\n') !== text) throw new Error('Stale data: ' + path);
  } else writeFileSync(path, text);
  console.log(name, Object.keys(rows).length);
}
