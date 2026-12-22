// Asset names are keys into AssetManifest.fx, never filesystem paths.
const types = {
  Normal: ['impact','#ffe5bf'], Fire: ['fireball','#ff6328'], Water: ['waterwisp','#36baff'],
  Grass: ['leaf1','#89ec47'], Electric: ['electroball','#ffdc32'], Ice: ['icicle','#77f5ff'],
  Fighting: ['fist','#ff633d'], Poison: ['poisonwisp','#ce67ff'], Ground: ['mudwisp','#dc994c'],
  Flying: ['feather','#9cdfff'], Psychic: ['mistball','#ff63ae'], Bug: ['greenmetal1','#cbef37'],
  Rock: ['rock1','#dfbd80'], Ghost: ['shadowball','#a476ff'], Dragon: ['bluefireball','#688cff'],
  Dark: ['blackwisp','#b38abf'], Steel: ['greenmetal2','#c6e0ff'], Fairy: ['petal','#ffa5ea']
};
const styles = new Map();
function group(preset, texture, names) {
  for (const id of names.split(' ')) styles.set(id, [preset,texture]);
}
group('cleave','sword','sacredsword secretsword leafblade kowtowcleave solarblade bitterblade psychocut stoneaxe ceaselessedge');
group('claw','rightclaw','dragonclaw shadowclaw honeclaws crushclaw direclaw metalclaw scratch furyswipes');
group('meteor','rock2','rockslide stoneedge rockblast headsmash rockthrow stealthrock rocktomb powergem ancientpower');
group('meteor','icicle','glaciallance iciclecrash iciclespear icespinner blizzard avalanche');
group('meteor','bluefireball','dracometeor dragonenergy meteormash meteorbeam dragonrush eternabeam');
group('meteor','shadowball','astralbarrage shadowforce phantomforce');
group('meteor','flareball','eruption magmastorm overheat fireblast heatcrash');
group('torrent','waterwisp','surf wavecrash waterfall muddywater waterspout originpulse hydropump aquajet flipturn watershuriken liquidation dive');
group('flare','flareball','flamethrower heatwave burningjealousy flamewheel incinerate flareblitz fierydance ragingfury firespin sacredfire eruption');
group('bolt','lightning','thunder thunderbolt discharge electrodrift wildcharge thunderclap thunderwave thunderfang volttackle voltswitch boltstrike boltbeak');
group('frost','iceball','icebeam freezedry icywind iceburn sheercold frostbreath aurorabeam');
group('beam','energyball','solarbeam solarblade hyperbeam dragonpulse flashcannon chargebeam signalbeam bugbuzz focusblast terablast luminacrash dazzlinggleam prismaticlaser psybeam');
group('pulse','mistball','psychic psyshock psychicnoise expandingforce storedpower futuresight moonblast moongeistbeam moonlight');
group('rift','rock3','earthquake bulldoze magnitude earthpower highhorsepower headlongrush fissure precipiceblades stompingtantrum dig');
group('wind','feather','hurricane bleakwindstorm tailwind gust whirlwind aerialace fly bravebird airslash aircutter acrobatics defog roost');
group('flurry','fist1','closecombat superpower machpunch fakeout bulletpunch surgingstrikes wickedblow bodypress focuspunch drainpunch armthrust knockoff');
group('cleave','rightslash','suckerpunch pursuit nightslash uturn xscissor playrough quickattack extremespeed sacredsword populationbomb');
group('bite','topbite','bite crunch fishiousrend psychicfangs hyperfang superfang ruination naturesmadness');
group('spores','leaf2','spore sleeppowder stunspore poisonpowder leechseed grassyglide leafstorm razorleaf petalblizzard');
group('hex','purplewisp','toxic sludgebomb sludgewave willowisp shadowball hex darkpulse nightshade spiritbreak dreameater');
group('prism','shine','trickroom magicroom wonderroom reflect lightscreen auroraveil imprison substitute');
group('aura','sword','swordsdance irondefense bulkup dragondance nastyplot calmmind quiverdance');
group('voice','sound','snarl partingshot taunt encore roar hypervoice boomburst sing growl');
group('aura','heart','followme helpinghand ragepowder decorate charm attract');
group('trap','caltrop','spikes'); group('trap','poisoncaltrop','toxicspikes'); group('trap','web','stickyweb');
group('nova','impact','explosion selfdestruct mistyexplosion mindblown finalgambit');
group('orb','energyball','aurasphere energyball pollenpuff');
group('orb','shadowball','shadowball');
group('bolt','electroball','buzzybuzz electroshot fusionbolt risingvoltage shockwave spark thundercage thundershock zapcannon zingzap zippyzap nuzzle doubleshock wildboltstorm');
group('flare','fireball','blueflare burnup ember firepledge flameburst fusionflare infernalparade inferno mysticalfire fierywrath lavaplume searingshot vcreate sizzlyslide flamecharge firelash');
group('torrent','waterwisp','brine chillingwater hydrosteam octazooka scald snipeshot steameruption watergun waterpledge waterpulse aquatail aquastep tripledive soak bubble');
group('frost','icicle','freezeshock freezingglare freezyfrost iceshard tripleaxel glaciate powdersnow');
group('wind','feather','aeroblast esperwing fairywind leaftornado ominouswind silverwind dragonascent dualwingbeat wingattack razorwind springtidestorm twister');
group('beam','shine','armorcannon dragonbreath dynamaxcannon fleurcannon lightofruin lusterpurge photongeyser technoblast terrainpulse coreenforcer');
group('meteor','rock1','ancientpower gravapple mountaingale rockwrecker smackdown diamondstorm landswrath');
group('meteor','shine','doomdesire judgment terastarstorm makeitrain');
group('rift','rock3','drillrun mudslap scorchingsands thousandwaves bulldoze');
group('cleave','rightchop','brickbreak crosschop dualchop karatechop throatchop falseswipe guillotine spacialrend');
group('spores','leaf1','bulletseed chloroblast flowertrick grasspledge leafage magicalleaf seedflare sappyseed petaldance woodhammer trailblaze worryseed');
group('pulse','mistball','confusion extrasensory glitzyglow hyperspacehole mistball mysticalpower psychoboost psystrike psywave hypnosis kinesis telekinesis trick');
group('vortex','waterwisp','whirlpool watersport');
group('vortex','gear','rapidspin mortalspin spinout gyroball steelroller geargrind rollout iceball');
group('vortex','blackwisp','darkestlariat brutalswing sandtomb sandsearstorm fierywrath darkpulse nightdaze');
group('barrage','bone','boneclub bonemerang bonerush shadowbone');
group('barrage','icicle','dragondarts pinmissile scaleshot spikecannon triplearrows twineedle thousandarrows poisonsting');
group('barrage','shine','swift barrage payday magnetbomb mirrorshot triattack');
group('bind','web','anchorshot bind clamp constrict infestation snaptrap visegrip wrap wringout block meanlook octolock spiderweb stringshot spiritshackle electroweb toxicthread');
group('bind','leaf1','grassknot vinewhip powerwhip ingrain forestscurse');
group('mist','poisonwisp','acidspray acid appleacid belch clearsmog corrosivegas darkvoid gastroacid gunkshot malignantchain poisongas sludge smog venoshock venomdrench sludgewave');
group('mist','wisp','aromaticmist cottonspore haze magicpowder powder sandattack smokescreen sweetscent yawn');
group('gaze','stare','babydolleyes confuseray disable foresight glare leer lockon mindreader miracleeye nightmare scaryface spite torment');
group('gaze','heart','captivate faketears flatter lovelykiss sweetkiss playnice tearfullook');
group('exchange','switchleft','guardsplit guardswap heartswap powersplit powerswap psychoshift skillswap speedswap switcheroo topsyturvy trick');
group('aura','shine','acupressure afteryou coaching dragoncheer instruct spotlight holdhands flowershield psychup reflecttype roleplay transform');
const guards = new Set('protect endure detect spikyshield kingsshield banefulbunker obstruct silktrap burningbulwark matblock wideguard quickguard craftyshield maxguard'.split(' '));
const healing = new Set('rest shoreup synthesis morningsun moonlight wish healingwish floralhealing healpulse strengthsap swallow painsplit junglehealing lunarblessing revivalblessing purify'.split(' '));

function profile(m, dex, fallback, batch, rank) {
  const [texture, color] = types[m.type];
  const status = m.category === 'Status', ultimate = !!(m.effects.isMax || m.effects.isZ);
  const area = fallback.doubles.targetScope === 'all_adjacent' || fallback.doubles.targetScope === 'all_enemies';
  let preset = status ? (fallback.targeting.mode === 'self_instant' ? 'aura' : 'hex') :
    area ? 'nova' : m.flags.includes('contact') ? 'strike' : 'orb';
  let image = texture;
  if (m.flags.includes('punch') || dex.multihit && m.flags.includes('contact')) {preset = 'flurry'; image = 'fist';}
  if (m.flags.includes('bite')) {preset = 'bite'; image = 'topbite';}
  if (m.flags.includes('slicing')) {preset = 'cleave'; image = 'rightslash';}
  if (m.flags.includes('sound')) {preset = 'voice'; image = 'sound';}
  if (m.id.includes('kick') || m.id === 'lowkick') {preset = 'strike'; image = 'foot';}
  if (m.id.includes('beam') || m.flags.includes('recharge')) preset = 'beam';
  if (dex.drain) preset = 'drain';
  if (dex.weather || dex.terrain || dex.pseudoWeather || dex.sideCondition) preset = 'field';
  if (ultimate) {
    preset = ({Electric:'bolt',Ice:'frost',Fire:'flare',Water:'torrent',Psychic:'pulse',Flying:'wind',Ground:'rift',Rock:'meteor',Dragon:'beam',Grass:'spores',Ghost:'hex',Dark:'claw'})[m.type] ?? 'nova';
  }
  if (styles.has(m.id)) [preset, image] = styles.get(m.id);
  if (guards.has(m.id)) [preset,image] = ['guard','shine'];
  if (dex.heal || healing.has(m.id)) [preset,image] = ['heal','heart'];
  const intensity = status ? .48 : ultimate ? 1.6 : +Math.min(1.45,.52 + (m.basePower || 65) / 160 + (dex.recoil ? .14 : 0)).toFixed(2);
  const beats = Array.isArray(dex.multihit) ? 5 : dex.multihit || (['flurry','claw','torrent','meteor','barrage'].includes(preset) ? 3 : 1);
  return {preset, texture:image, dynamicLightColor:color, intensity, beats,
    durationFrames: status ? 32 : ultimate ? 42 : m.priority > 0 ? 13 : 15 + Math.round(intensity*6),
    cameraShake:status ? 0 : +(intensity*.32).toFixed(2),
    hitstopSec:status ? 0 : dex.multihit ? .025 : intensity >= 1.2 ? .05 : intensity >= .9 ? .04 : .03,
    batch, rank};
}
module.exports = {profile, guards};
