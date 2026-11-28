"""Builds the live-test world from the game's own saves, so it is plain text and is rebuilt after a game update.

It starts from copies of the game's Empty World and Moon Base templates and adds a moon, grids of each size and kind of owner, subgrids on
rotors, wheels, landing gear and connectors, and programmable blocks that run scripts of known cost. Nothing else in the world changes.

    python make_world.py <Empty World folder> <Moon Base sector file> <output folder>

The scripts are in this file. Each programmable block sits on a static grid of its own with a battery, and its custom name says what it is for.
The run times are targets that the scripts tune themselves to, because a loop that takes 1 ms on one host takes something else on another.
"""
import datetime
import os
import re
import shutil
import sys
from xml.sax.saxutils import escape

OLD_PLAYER = 144115188075855895  # The Empty World's own identity, renamed so the save stays consistent.
OLD_PLAYER_STEAM = 76561190000000001
RECENT_PLAYER = 144115188075855897
RECENT_PLAYER_STEAM = 76561190000000002
NPC = 144115188075855896  # The Empty World's pirates.
CALLER = 144115188075855898
CALLER_STEAM = 76561190000000003
COMBINED = 144115188075855899
COMBINED_STEAM = 76561190000000005
PLAYERS = ((CALLER, CALLER_STEAM, 'LiveCaller'), (COMBINED, COMBINED_STEAM, 'LiveCombined'))

ORIGIN = (1000.0, 1000.0, 1000.0)
SPACING = 80.0
LARGE_BLOCK = 2.5
ROW_Z = 300.0


class Ids:
    next = 510000000000000000

    @classmethod
    def new(cls):
        cls.next += 1
        return cls.next


# ---- Blocks and grids

def block(kind, subtype, position, extra='', entity=None, forward='Forward', up='Up'):
    entity_id = f'<EntityId>{entity}</EntityId>' if entity else ''
    x, y, z = position
    return (f'<MyObjectBuilder_CubeBlock xsi:type="MyObjectBuilder_{kind}"><SubtypeName>{subtype}</SubtypeName>{entity_id}'
            f'<Min x="{x}" y="{y}" z="{z}" /><BlockOrientation Forward="{forward}" Up="{up}" />{extra}</MyObjectBuilder_CubeBlock>')


def armor(position, size='Large'):
    return block('CubeBlock', f'{size}BlockArmorBlock', position)


def owned(owner):
    return f'<Owner>{owner}</Owner><BuiltBy>{owner}</BuiltBy><ShareMode>None</ShareMode>'


def cargo(position, owner, size='Large'):
    return block('CargoContainer', f'{size}BlockSmallContainer', position, owned(owner), Ids.new())


def grid(name, position, blocks, size='Large', static=False, entity=None):
    x, y, z = position
    return (f'<MyObjectBuilder_EntityBase xsi:type="MyObjectBuilder_CubeGrid"><SubtypeName /><EntityId>{entity or Ids.new()}</EntityId>'
            '<PersistentFlags>CastShadows InScene</PersistentFlags><PositionAndOrientation>'
            f'<Position x="{x}" y="{y}" z="{z}" /><Forward x="0" y="0" z="-1" /><Up x="0" y="1" z="0" /></PositionAndOrientation>'
            f'<GridSizeEnum>{size}</GridSizeEnum><CubeBlocks>{"".join(blocks)}</CubeBlocks><IsStatic>{str(static).lower()}</IsStatic>'
            f'<DisplayName>{name}</DisplayName><DestructibleBlocks>true</DestructibleBlocks></MyObjectBuilder_EntityBase>')


def hull(size='Large'):
    return [armor((x, 0, 0), size) for x in range(3)] + [armor((0, 1, 0), size), armor((2, 1, 0), size)]


def plain(name, at, owner=None, size='Large', static=False):
    blocks = hull(size)
    if owner:
        blocks.append(cargo((1, 0, 1), owner, size))
    return [grid(name, at, blocks, size, static)]


def sub_at(at):
    return (at[0] + LARGE_BLOCK, at[1] + 2 * LARGE_BLOCK, at[2])


def rotor_pair(parent_name, sub_name, at, owner, sub_owner=None):
    """A parent grid with a player's container and rotor, and a subgrid on the rotor."""
    stator, head = Ids.new(), Ids.new()
    extra = f'{owned(owner)}<Enabled>true</Enabled><TopBlockId>{head}</TopBlockId><IsWelded>false</IsWelded>'
    parent = hull() + [cargo((0, 0, 1), owner), block('MotorStator', 'LargeStator', (1, 1, 0), extra, stator)]
    sub = [block('MotorRotor', 'LargeRotor', (0, 0, 0), f'<ParentEntityId>{stator}</ParentEntityId><YieldLastComponent>false</YieldLastComponent>', head),
           armor((0, 1, 0))]
    if sub_owner:
        sub.append(cargo((0, 2, 0), sub_owner))
    return [grid(parent_name, at, parent), grid(sub_name, sub_at(at), sub)]


def wheel_pair(parent_name, sub_name, at, owner):
    """A player's grid with a wheel, whose grid has no owned blocks."""
    suspension, wheel = Ids.new(), Ids.new()
    extra = f'{owned(owner)}<Enabled>true</Enabled><TopBlockId>{wheel}</TopBlockId><IsWelded>false</IsWelded>'
    parent = hull() + [cargo((0, 0, 1), owner), block('MotorSuspension', 'Suspension1x1', (1, 1, 0), extra, suspension)]
    tyre = [block('Wheel', 'RealWheel1x1', (0, 0, 0), f'<ParentEntityId>{suspension}</ParentEntityId><YieldLastComponent>false</YieldLastComponent>', wheel)]
    return [grid(parent_name, at, parent), grid(sub_name, sub_at(at), tyre)]


def gear_pair(parent_name, sub_name, at, owner):
    """A player's grid held by a locked landing gear to a grid with no owned blocks."""
    sub_id = Ids.new()
    gear = (f'{owned(owner)}<Enabled>true</Enabled><IsLocked>true</IsLocked><AttachedEntityId>{sub_id}</AttachedEntityId>'
            '<LockMode>Locked</LockMode>')
    parent = hull() + [cargo((0, 0, 1), owner), block('LandingGear', 'LargeBlockLandingGear', (1, 1, 0), gear, Ids.new(), 'Forward', 'Down')]
    return [grid(parent_name, at, parent), grid(sub_name, sub_at(at), [armor((0, 0, 0)), armor((0, 1, 0))], entity=sub_id)]


def connector_pair(parent_name, sub_name, at, owner):
    """A player's grid docked by connectors to a grid with no owned blocks."""
    near, far = Ids.new(), Ids.new()
    state = '<Enabled>true</Enabled><Connected>true</Connected><ConnectedEntityId>{}</ConnectedEntityId>'
    parent = hull() + [cargo((0, 0, 1), owner), block('ShipConnector', 'Connector', (1, 1, 0), owned(owner) + state.format(far), near, 'Up', 'Forward')]
    sub = [block('ShipConnector', 'Connector', (0, 0, 0), state.format(near), far, 'Down', 'Forward'), armor((0, 1, 0))]
    return [grid(parent_name, at, parent), grid(sub_name, sub_at(at), sub)]


def pad(name, at):
    """A static plate just under a grid. 0.1 m of air keeps the two from starting inside each other."""
    plate = [armor((x, 0, z)) for x in range(-1, 4) for z in range(-1, 3)]
    return [grid(name, (at[0], at[1] - LARGE_BLOCK - 0.1, at[2]), plate, static=True)]


def grids(moon_position=None, moon_radius=None):
    """Every plain grid, as sector objects."""
    def at(slot):
        return (ORIGIN[0] + slot * SPACING, ORIGIN[1], ORIGIN[2])

    result = []
    for slot, build in enumerate([
        lambda p: plain('player-large', p, OLD_PLAYER),
        lambda p: plain('player-recent', p, RECENT_PLAYER),
        lambda p: plain('player-small', p, OLD_PLAYER, 'Small'),
        lambda p: plain('npc-large', p, NPC),
        lambda p: plain('npc-small', p, NPC, 'Small'),
        lambda p: plain('unowned-large', p),
        lambda p: plain('unowned-small', p, size='Small'),
        lambda p: plain('already-static', p, OLD_PLAYER, static=True),
        lambda p: rotor_pair('rotor-parent', 'rotor-sub-owned', p, OLD_PLAYER, OLD_PLAYER),
        lambda p: rotor_pair('rotor-parent-2', 'rotor-sub-bare', p, OLD_PLAYER),
        lambda p: gear_pair('gear-parent', 'gear-sub-bare', p, OLD_PLAYER),
        lambda p: connector_pair('connector-parent', 'connector-sub-bare', p, OLD_PLAYER),
        lambda p: wheel_pair('wheel-parent', 'wheel-sub', p, OLD_PLAYER),
    ]):
        result += build(at(slot))
    if moon_position:
        # Inside the moon's gravity, each on a static pad, because a grid left to fall hits the moon about a minute later.
        x, y, z = moon_position
        high = moon_radius + 2500
        for name, where, build in (('planet-pad', (x, y + high, z), lambda p: plain('planet-large', p, OLD_PLAYER)),
                                   ('planet-pad-2', (x + SPACING, y + high, z), lambda p: rotor_pair('planet-rotor-parent', 'planet-rotor-sub', p, OLD_PLAYER))):
            result += pad(name, where) + build(where)
    return result


# ---- Programmable block scripts

# Scans a string a tuned number of times. It allocates nothing, so a collection does not hide the run from a plugin that skips those.
TUNED = '''
string text = new string('x', 200000);
double loops = 10;
int runs;
bool tune;
const double Target = %TARGET%;
public Program() { Runtime.UpdateFrequency = UpdateFrequency.%FREQUENCY%; }
public void Main(string argument, UpdateType updateSource)
{
    if (argument.StartsWith("GracefulShutDown::")) { Me.CustomData = argument; tune = false; return; }
    double last = Runtime.LastRunTimeMs;
    if (tune && last > 0) loops = Math.Max(1, Math.Min(5000, loops * Math.Max(0.5, Math.Min(2, (%NOW%) / last))));
    bool spike = ++runs % 40 == 0;
    tune = !spike;
    int count = (int)loops * (spike ? %SPIKE% : 1);
    int found = 0;
    for (int i = 0; i < count; i++) found += text.IndexOf('y');
    Echo(count.ToString());
}
'''
MEMORY = '''
byte[] held = new byte[11000000];
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update10; held[5] = 1; }
public void Main(string argument, UpdateType updateSource) { Echo(held.Length.ToString()); }
'''
HOSTILE = '''
List<object> self = new List<object>();
Action chain;
public Program()
{
    self.Add(self);
    chain = () => self.Add(chain);
    for (int i = 0; i < 2000; i++) { var next = new List<object>(); next.Add(self); self = next; }
    Runtime.UpdateFrequency = UpdateFrequency.Update10;
}
public void Main(string argument, UpdateType updateSource) { Echo(self.Count.ToString()); }
'''
FAULT = '''
int runs;
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update10; }
public void Main(string argument, UpdateType updateSource) { if (++runs == 3) throw new Exception("planned fault"); }
'''
SELF_ON = '''
public Program() { Me.Enabled = true; Runtime.UpdateFrequency = UpdateFrequency.Update100; }
public void Save() { Me.Enabled = true; Storage = "saved"; }
public void Main(string argument, UpdateType updateSource) { Echo("running"); }
'''
ANSWERS = '''
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update100; }
public void Main(string argument, UpdateType updateSource) { if (argument.Length > 0) Me.CustomData = argument; }
'''
STORAGE = '''
int runs;
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update100; }
public void Main(string argument, UpdateType updateSource) { Storage = "run" + (++runs); }
'''
COUNTS = '''
int runs;
public Program() { Runtime.UpdateFrequency = UpdateFrequency.%FREQUENCY%; }
public void Main(string argument, UpdateType updateSource) { runs++; Me.CustomData = runs > 50 ? "ran over 50 times" : ""; }
'''


def tuned(target, frequency='Update10', now='Target', spike=1):
    return TUNED.replace('%TARGET%', str(target)).replace('%FREQUENCY%', frequency).replace('%NOW%', now).replace('%SPIKE%', str(spike))


LIGHT = tuned(0.05)
SLOW = tuned(1.5)
INSTANT = tuned(12, now='Runtime.LifetimeTicks < 5400 ? 0.1 : Target')
SHARE = tuned(0.6)


def programmable(name, position, owner, program, enabled):
    who = owned(owner) if owner else ''
    extra = f'{who}<CustomName>{name}</CustomName><Enabled>{str(enabled).lower()}</Enabled><Program>{escape(program)}</Program>'
    return block('MyProgrammableBlock', 'LargeProgrammableBlock', position, extra, Ids.new())


def battery(position):
    extra = '<Enabled>true</Enabled><CurrentStoredPower>3</CurrentStoredPower><ProducerEnabled>true</ProducerEnabled><MaxStoredPower>3</MaxStoredPower>'
    return block('BatteryBlock', 'LargeBlockBatteryBlock', position, extra, Ids.new())


def pb_grid(name, at, *blocks):
    """A static grid with a battery and these programmable blocks, each (name, owner, script, on)."""
    parts = [armor((x, 0, 0)) for x in range(len(blocks) + 2)] + [battery((0, 1, 0))]
    parts += [programmable(n, (i + 1, 1, 0), owner, program, on) for i, (n, owner, program, on) in enumerate(blocks)]
    return grid(name, at, parts, static=True)


def zone(name, at, allowed):
    x, y, z = at
    return (f'<MyObjectBuilder_EntityBase xsi:type="MyObjectBuilder_SafeZone"><SubtypeName /><EntityId>{Ids.new()}</EntityId><PersistentFlags>InScene</PersistentFlags>'
            f'<PositionAndOrientation><Position x="{x}" y="{y}" z="{z}" /><Forward x="0" y="0" z="-1" /><Up x="0" y="1" z="0" /></PositionAndOrientation>'
            f'<Radius>30</Radius><Enabled>true</Enabled><AllowedActions>{allowed}</AllowedActions><Shape>Sphere</Shape><DisplayName>{name}</DisplayName></MyObjectBuilder_EntityBase>')


def programmable_objects():
    """Every programmable grid and safe zone, as sector objects."""
    player, recent, npc = OLD_PLAYER, RECENT_PLAYER, NPC

    def at(row):
        return (ORIGIN[0], ORIGIN[1], ORIGIN[2] + ROW_Z + row * SPACING)

    return [
        pb_grid('pb-light', at(0), ('pb-light', player, LIGHT, True), ('pb-answers', player, ANSWERS, True)),
        pb_grid('pb-caller', at(1), ('pb-caller-light', CALLER, LIGHT, True), ('pb-caller-slow', CALLER, SLOW, True)),
        pb_grid('pb-single', at(2), ('pb-single', player, SLOW, True)),
        pb_grid('pb-average', at(3), ('pb-average', recent, tuned(0.6, 'Update1'), True),
                ('pb-outlier', recent, tuned(0.1, 'Update1', spike=20), True)),
        pb_grid('pb-instant', at(4), ('pb-instant', player, INSTANT, True)),
        pb_grid('pb-memory', at(5), ('pb-memory', player, MEMORY, True)),
        pb_grid('pb-hostile', at(6), ('pb-hostile', recent, HOSTILE, True)),
        pb_grid('pb-combined', at(7), *[(f'pb-combined-{i}', COMBINED, SHARE, True) for i in range(1, 7)]),
        pb_grid('pb-npc', at(8), ('pb-npc', npc, LIGHT, True), ('pb-npc-off', npc, SELF_ON, False)),
        pb_grid('pb-unowned', at(9), ('pb-unowned', None, LIGHT, True)),
        pb_grid('pb-off', at(10), ('pb-off', player, SELF_ON, False)),
        pb_grid('pb-fault', at(11), ('pb-fault', player, FAULT, True)),
        pb_grid('pb-timed', at(12), *[(f'pb-{frequency.lower()}', recent, COUNTS.replace('%FREQUENCY%', frequency), True) for frequency in ('Update1', 'Update10', 'Update100')]),
        pb_grid('pb-zone-safe', at(13), ('pb-zone-slow', player, SLOW, True), ('pb-zone-instant', player, INSTANT, True)),
        zone('zone-safe', at(13), 'Shooting Drilling Welding Grinding'),
        pb_grid('pb-zone-open', at(14), ('pb-zone-open', player, SLOW, True)),
        zone('zone-open', at(14), 'Damage Shooting Drilling Welding Grinding'),
        pb_grid('pb-storage', at(15), ('pb-storage', player, STORAGE, True)),
    ]


# ---- The save

def moon(text):
    """The Moon from the game's Moon Base save, with where it sits and how big it is."""
    planet = re.search(r'<MyObjectBuilder_EntityBase xsi:type="MyObjectBuilder_Planet">.*?</MyObjectBuilder_EntityBase>', text, re.S).group(0)
    p = re.search(r'<Position x="([-\d.]+)" y="([-\d.]+)" z="([-\d.]+)"', planet)
    # A save holds a planet's lowest corner, not its centre. Its size is the first power of two that fits it.
    hills = float(re.search(r'<MaximumHillRadius>([\d.]+)</MaximumHillRadius>', planet).group(1))
    size = 32
    while size < 2 * hills:
        size *= 2
    centre = tuple(float(v) + size / 2 for v in p.groups())
    return planet, centre, float(re.search(r'<Radius>([\d.]+)</Radius>', planet).group(1))


def add_player(checkpoint, now, identity_id, steam, name):
    """Copies the save's only player as one who logged out moments ago."""
    item = re.search(r'<AllPlayersData>\s*<dictionary>\s*(<item>.*?</item>)', checkpoint, re.S).group(1)
    copy = item.replace(str(OLD_PLAYER_STEAM), str(steam)).replace(str(OLD_PLAYER), str(identity_id)).replace('LivePlayer', name)
    checkpoint = checkpoint.replace(item, item + copy, 1)
    identity = (f'<MyObjectBuilder_Identity><IdentityId>{identity_id}</IdentityId><DisplayName>{name}</DisplayName>'
                f'<CharacterEntityId>0</CharacterEntityId><Model>Default_Astronaut</Model><BlockLimitModifier>0</BlockLimitModifier>'
                f'<LastLoginTime>{now}</LastLoginTime><LastLogoutTime>{now}</LastLogoutTime></MyObjectBuilder_Identity>')
    return checkpoint.replace('</Identities>', identity + '</Identities>', 1)


def server_settings(text):
    """An Empty World save says OFFLINE, where everyone is an Owner. Trash removal is off because it deletes small grids far from a player."""
    return text.replace('<OnlineMode>OFFLINE</OnlineMode>', '<OnlineMode>PRIVATE</OnlineMode><TrashRemovalEnabled>false</TrashRemovalEnabled>')


def build(empty_world, moon_sector, out):
    """Writes the save to out, from copies of the game's Empty World and Moon Base saves."""
    Ids.next = 510000000000000000
    os.makedirs(out, exist_ok=True)

    def read(name):
        with open(os.path.join(empty_world, name), encoding='utf-8') as f:
            return f.read()

    with open(moon_sector, encoding='utf-8') as f:
        planet, moon_position, moon_radius = moon(f.read())
    objects = planet + ''.join(grids(moon_position, moon_radius) + programmable_objects())
    sector = re.sub(r'<SectorObjects>.*</SectorObjects>', lambda _: f'<SectorObjects>{objects}</SectorObjects>', read('SANDBOX_0_0_0_.sbs'), flags=re.S)

    now = datetime.datetime.now().strftime('%Y-%m-%dT%H:%M:%S')
    checkpoint = server_settings(read('Sandbox.sbc'))
    checkpoint = re.sub(r'<ControlledEntities>.*?</ControlledEntities>', '<ControlledEntities><dictionary /></ControlledEntities>', checkpoint, flags=re.S)
    checkpoint = checkpoint.replace('<CameraController>Entity</CameraController>', '<CameraController>Spectator</CameraController>')
    checkpoint = re.sub(r'<CharacterEntityId>\d+</CharacterEntityId>', '<CharacterEntityId>0</CharacterEntityId>', checkpoint)
    checkpoint = re.sub(r'<ClientId>\d+</ClientId>', f'<ClientId>{OLD_PLAYER_STEAM}</ClientId>', checkpoint)
    checkpoint = checkpoint.replace('Skinface', 'LivePlayer').replace('<Connected>true</Connected>', '<Connected>false</Connected>')
    for identity, steam, name in [(RECENT_PLAYER, RECENT_PLAYER_STEAM, 'LiveRecent')] + list(PLAYERS):
        checkpoint = add_player(checkpoint, now, identity, steam, name)
    checkpoint = checkpoint.replace('</LastLoginTime>\n    </MyObjectBuilder_Identity>', '</LastLoginTime>\n      <LastLogoutTime>2016-12-19T15:09:41</LastLogoutTime>\n    </MyObjectBuilder_Identity>')
    checkpoint = re.sub(r'<NonPlayerIdentities\s*/>|<NonPlayerIdentities>.*?</NonPlayerIdentities>', f'<NonPlayerIdentities><long>{NPC}</long></NonPlayerIdentities>', checkpoint, flags=re.S)

    with open(os.path.join(out, 'SANDBOX_0_0_0_.sbs'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(sector)
    with open(os.path.join(out, 'Sandbox.sbc'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(checkpoint)
    # The moon's terrain lives in files of their own beside the save.
    for name in os.listdir(empty_world):
        if name.endswith('.vx2'):
            shutil.copy(os.path.join(empty_world, name), out)
    with open(os.path.join(out, 'Sandbox_config.sbc'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(server_settings(read('Sandbox_config.sbc')))

    text = sector
    return text.count('MyObjectBuilder_CubeGrid"'), text.count('MyObjectBuilder_MyProgrammableBlock')


if __name__ == '__main__':
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    grids_made, blocks_made = build(*sys.argv[1:4])
    print(f'world written to {sys.argv[3]}: {grids_made} grids, {blocks_made} programmable blocks')
