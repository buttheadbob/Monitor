# Copyright (c) 2026 SentorX
"""Build the live-test world from the game's own saves.

The world is plain text, so it can be rebuilt after a game update. It starts from
copies of the game's Empty World and Moon Base templates and adds a moon, grids of each
size and kind of owner, subgrids on rotors, wheels, landing gear and connectors, and
programmable blocks that run scripts of known cost. Nothing else in the world changes.

    python -m runner.make_world <Empty World folder> <Moon Base sector file>
        <output folder>

The scripts are in this file. Each programmable block sits on a static grid of its own
with a battery, and its custom name says what it is for. The run times are targets that
the scripts tune themselves to, because a loop that takes 1 ms on one host takes
something else on another.
"""

from __future__ import annotations

import datetime as dt
import html
import re
import shutil
import sys
from dataclasses import dataclass, field
from pathlib import Path
from typing import TYPE_CHECKING, NamedTuple

if TYPE_CHECKING:
    from collections.abc import Callable, Sequence

Point = tuple[float, float, float]
Cell = tuple[int, int, int]

# The Empty World's own identity, renamed so the save stays consistent.
OLD_PLAYER = 144115188075855895
OLD_PLAYER_STEAM = 76561190000000001
RECENT_PLAYER = 144115188075855897
RECENT_PLAYER_STEAM = 76561190000000002
NPC = 144115188075855896  # The Empty World's pirates.
CALLER = 144115188075855898
CALLER_STEAM = 76561190000000003
COMBINED = 144115188075855899
COMBINED_STEAM = 76561190000000005
ADDED_PLAYERS = (
    (RECENT_PLAYER, RECENT_PLAYER_STEAM, "LiveRecent"),
    (CALLER, CALLER_STEAM, "LiveCaller"),
    (COMBINED, COMBINED_STEAM, "LiveCombined"),
)

ORIGIN: Point = (1000.0, 1000.0, 1000.0)
SPACING = 80.0
LARGE_BLOCK = 2.5
ROW_Z = 300.0
# How far above the moon's surface its grids sit, which is inside its gravity.
ABOVE_MOON = 2500
FIRST_ID = 510000000000000000
SECTOR = "SANDBOX_0_0_0_.sbs"
CHECKPOINT = "Sandbox.sbc"
CONFIG = "Sandbox_config.sbc"


class Ids:
    """Entity ids that nothing else in the save uses."""

    last = FIRST_ID

    @classmethod
    def new(cls) -> int:
        """Return the next free id."""
        cls.last += 1
        return cls.last


# ---- Blocks and grids


def tag(name: str, value: object) -> str:
    """Return one XML element."""
    return f"<{name}>{value}</{name}>"


def vector(name: str, at: Sequence[float]) -> str:
    """Return one XML element with x, y and z."""
    x, y, z = at
    return f'<{name} x="{x}" y="{y}" z="{z}" />'


def typed(element: str, kind: str, content: str) -> str:
    """Return one of the game's objects, whose type is in an attribute."""
    name = f"MyObjectBuilder_{element}"
    return f'<{name} xsi:type="MyObjectBuilder_{kind}">{content}</{name}>'


def flag(*, on: bool) -> str:
    """Return a bool as the game's saves write it."""
    return str(on).lower()


def placed(at: Point) -> str:
    """Return where an entity sits, with no rotation."""
    return tag(
        "PositionAndOrientation",
        vector("Position", at)
        + vector("Forward", (0, 0, -1))
        + vector("Up", (0, 1, 0)),
    )


class Model(NamedTuple):
    """A block type of the game, and which way it is built."""

    kind: str
    subtype: str
    forward: str = "Forward"
    up: str = "Up"


def block(model: Model, cell: Cell, extra: str = "", entity: int | None = None) -> str:
    """Return a block."""
    facing = f'<BlockOrientation Forward="{model.forward}" Up="{model.up}" />'
    entity_id = tag("EntityId", entity) if entity else ""
    content = (
        tag("SubtypeName", model.subtype)
        + entity_id
        + vector("Min", cell)
        + facing
        + extra
    )
    return typed("CubeBlock", model.kind, content)


def armor(cell: Cell, size: str = "Large") -> str:
    """Return an armor block."""
    return block(Model("CubeBlock", f"{size}BlockArmorBlock"), cell)


def owned(owner: int) -> str:
    """Return the part of a block that says whose it is."""
    return tag("Owner", owner) + tag("BuiltBy", owner) + tag("ShareMode", "None")


def cargo(cell: Cell, owner: int, size: str = "Large") -> str:
    """Return a container that belongs to someone, which decides who owns the grid."""
    model = Model("CargoContainer", f"{size}BlockSmallContainer")
    return block(model, cell, owned(owner), Ids.new())


@dataclass(frozen=True)
class Grid:
    """A grid of the world."""

    name: str
    at: Point
    blocks: Sequence[str]
    size: str = "Large"
    static: bool = False
    entity: int = field(default_factory=Ids.new)

    def xml(self) -> str:
        """Return the grid as a sector object."""
        return typed(
            "EntityBase",
            "CubeGrid",
            "<SubtypeName />"
            + tag("EntityId", self.entity)
            + tag("PersistentFlags", "CastShadows InScene")
            + placed(self.at)
            + tag("GridSizeEnum", self.size)
            + tag("CubeBlocks", "".join(self.blocks))
            + tag("IsStatic", flag(on=self.static))
            + tag("DisplayName", self.name)
            + tag("DestructibleBlocks", "true"),
        )


def hull(size: str = "Large") -> list[str]:
    """Return the five armor blocks every plain grid is made of."""
    cells: list[Cell] = [(0, 0, 0), (1, 0, 0), (2, 0, 0), (0, 1, 0), (2, 1, 0)]
    return [armor(cell, size) for cell in cells]


def plain(
    name: str,
    at: Point,
    owner: int | None = None,
    size: str = "Large",
    *,
    static: bool = False,
) -> list[str]:
    """Return a grid of its own."""
    blocks = hull(size)
    if owner:
        blocks.append(cargo((1, 0, 1), owner, size))
    return [Grid(name, at, blocks, size, static).xml()]


def sub_at(at: Point) -> Point:
    """Return where a subgrid sits, on top of the block that holds it."""
    return (at[0] + LARGE_BLOCK, at[1] + 2 * LARGE_BLOCK, at[2])


def holds_top(owner: int, top: int) -> str:
    """Return the part of a rotor or a suspension that names what is on it."""
    return (
        owned(owner)
        + tag("Enabled", "true")
        + tag("TopBlockId", top)
        + tag("IsWelded", "false")
    )


def on_top_of(base: int) -> str:
    """Return the part of a rotor head or a wheel that names what holds it."""
    return tag("ParentEntityId", base) + tag("YieldLastComponent", "false")


def rotor_pair(
    parent_name: str,
    sub_name: str,
    at: Point,
    owner: int,
    sub_owner: int | None = None,
) -> list[str]:
    """Return a player's grid with a rotor, and a subgrid on the rotor."""
    stator, head = Ids.new(), Ids.new()
    base = Model("MotorStator", "LargeStator")
    parent = [
        *hull(),
        cargo((0, 0, 1), owner),
        block(base, (1, 1, 0), holds_top(owner, head), stator),
    ]
    top = Model("MotorRotor", "LargeRotor")
    sub = [block(top, (0, 0, 0), on_top_of(stator), head), armor((0, 1, 0))]
    if sub_owner:
        sub.append(cargo((0, 2, 0), sub_owner))
    return [
        Grid(parent_name, at, parent).xml(),
        Grid(sub_name, sub_at(at), sub).xml(),
    ]


def wheel_pair(parent_name: str, sub_name: str, at: Point, owner: int) -> list[str]:
    """Return a player's grid with a wheel, whose grid has no owned blocks."""
    suspension, wheel = Ids.new(), Ids.new()
    base = Model("MotorSuspension", "Suspension1x1")
    parent = [
        *hull(),
        cargo((0, 0, 1), owner),
        block(base, (1, 1, 0), holds_top(owner, wheel), suspension),
    ]
    tyre = Model("Wheel", "RealWheel1x1")
    sub = [block(tyre, (0, 0, 0), on_top_of(suspension), wheel)]
    return [
        Grid(parent_name, at, parent).xml(),
        Grid(sub_name, sub_at(at), sub).xml(),
    ]


def gear_pair(parent_name: str, sub_name: str, at: Point, owner: int) -> list[str]:
    """Return a player's grid held by a landing gear to a grid nobody owns."""
    sub_id = Ids.new()
    gear = Model("LandingGear", "LargeBlockLandingGear", up="Down")
    locked = (
        owned(owner)
        + tag("Enabled", "true")
        + tag("IsLocked", "true")
        + tag("AttachedEntityId", sub_id)
        + tag("LockMode", "Locked")
    )
    parent = [
        *hull(),
        cargo((0, 0, 1), owner),
        block(gear, (1, 1, 0), locked, Ids.new()),
    ]
    sub = [armor((0, 0, 0)), armor((0, 1, 0))]
    return [
        Grid(parent_name, at, parent).xml(),
        Grid(sub_name, sub_at(at), sub, entity=sub_id).xml(),
    ]


def connected_to(other: int) -> str:
    """Return the part of a connector that says what it is docked to."""
    return (
        tag("Enabled", "true")
        + tag("Connected", "true")
        + tag("ConnectedEntityId", other)
    )


def connector_pair(parent_name: str, sub_name: str, at: Point, owner: int) -> list[str]:
    """Return a player's grid docked by connectors to a grid nobody owns."""
    near, far = Ids.new(), Ids.new()
    upward = Model("ShipConnector", "Connector", "Up", "Forward")
    downward = Model("ShipConnector", "Connector", "Down", "Forward")
    parent = [
        *hull(),
        cargo((0, 0, 1), owner),
        block(upward, (1, 1, 0), owned(owner) + connected_to(far), near),
    ]
    sub = [block(downward, (0, 0, 0), connected_to(near), far), armor((0, 1, 0))]
    return [
        Grid(parent_name, at, parent).xml(),
        Grid(sub_name, sub_at(at), sub).xml(),
    ]


def pad(name: str, at: Point) -> list[str]:
    """Return a static plate just under a grid.

    0.1 m of air keeps the two from starting inside each other.
    """
    plate = [armor((x, 0, z)) for x in range(-1, 4) for z in range(-1, 3)]
    under = (at[0], at[1] - LARGE_BLOCK - 0.1, at[2])
    return [Grid(name, under, plate, static=True).xml()]


def grids(moon: Moon | None = None) -> list[str]:
    """Return every plain grid, as sector objects."""
    builders: list[Callable[[Point], list[str]]] = [
        lambda p: plain("player-large", p, OLD_PLAYER),
        lambda p: plain("player-recent", p, RECENT_PLAYER),
        lambda p: plain("player-small", p, OLD_PLAYER, "Small"),
        lambda p: plain("npc-large", p, NPC),
        lambda p: plain("npc-small", p, NPC, "Small"),
        lambda p: plain("unowned-large", p),
        lambda p: plain("unowned-small", p, size="Small"),
        lambda p: plain("already-static", p, OLD_PLAYER, static=True),
        lambda p: rotor_pair(
            "rotor-parent", "rotor-sub-owned", p, OLD_PLAYER, OLD_PLAYER
        ),
        lambda p: rotor_pair("rotor-parent-2", "rotor-sub-bare", p, OLD_PLAYER),
        lambda p: gear_pair("gear-parent", "gear-sub-bare", p, OLD_PLAYER),
        lambda p: connector_pair(
            "connector-parent", "connector-sub-bare", p, OLD_PLAYER
        ),
        lambda p: wheel_pair("wheel-parent", "wheel-sub", p, OLD_PLAYER),
    ]
    result: list[str] = []
    for slot, build_grid in enumerate(builders):
        result += build_grid((ORIGIN[0] + slot * SPACING, ORIGIN[1], ORIGIN[2]))
    if moon:
        # Inside the moon's gravity, each on a static pad, because a grid left to fall
        # hits the moon about a minute later.
        x, y, z = moon.centre
        high = moon.radius + ABOVE_MOON
        first, second = (x, y + high, z), (x + SPACING, y + high, z)
        result += pad("planet-pad", first)
        result += plain("planet-large", first, OLD_PLAYER)
        result += pad("planet-pad-2", second)
        result += rotor_pair(
            "planet-rotor-parent", "planet-rotor-sub", second, OLD_PLAYER
        )
    return result


# ---- Programmable block scripts

# Scans a string a tuned number of times. It allocates nothing, so a collection does not
# hide the run from a plugin that skips those.
TUNED = """
string text = new string('x', 200000);
double loops = 10;
int runs;
bool tune;
const double Target = %TARGET%;
public Program() { Runtime.UpdateFrequency = UpdateFrequency.%FREQUENCY%; }
public void Main(string argument, UpdateType updateSource)
{
    if (argument.StartsWith("GracefulShutDown::"))
    {
        Me.CustomData = argument;
        tune = false;
        return;
    }
    double last = Runtime.LastRunTimeMs;
    if (tune && last > 0)
    {
        double step = Math.Max(0.5, Math.Min(2, (%NOW%) / last));
        loops = Math.Max(1, Math.Min(5000, loops * step));
    }
    bool spike = ++runs % 40 == 0;
    tune = !spike;
    int count = (int)loops * (spike ? %SPIKE% : 1);
    int found = 0;
    for (int i = 0; i < count; i++) found += text.IndexOf('y');
    Echo(count.ToString());
}
"""
MEMORY = """
byte[] held = new byte[11000000];
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update10; held[5] = 1; }
public void Main(string argument, UpdateType updateSource)
{
    Echo(held.Length.ToString());
}
"""
HOSTILE = """
List<object> self = new List<object>();
Action chain;
public Program()
{
    self.Add(self);
    chain = () => self.Add(chain);
    for (int i = 0; i < 2000; i++)
    {
        var next = new List<object>();
        next.Add(self);
        self = next;
    }
    Runtime.UpdateFrequency = UpdateFrequency.Update10;
}
public void Main(string argument, UpdateType updateSource)
{
    Echo(self.Count.ToString());
}
"""
FAULT = """
int runs;
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update10; }
public void Main(string argument, UpdateType updateSource)
{
    if (++runs == 3) throw new Exception("planned fault");
}
"""
SELF_ON = """
public Program()
{
    Me.Enabled = true;
    Runtime.UpdateFrequency = UpdateFrequency.Update100;
}
public void Save() { Me.Enabled = true; Storage = "saved"; }
public void Main(string argument, UpdateType updateSource) { Echo("running"); }
"""
ANSWERS = """
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update100; }
public void Main(string argument, UpdateType updateSource)
{
    if (argument.Length > 0) Me.CustomData = argument;
}
"""
STORAGE = """
int runs;
public Program() { Runtime.UpdateFrequency = UpdateFrequency.Update100; }
public void Main(string argument, UpdateType updateSource)
{
    Storage = "run" + (++runs);
}
"""
COUNTS = """
int runs;
public Program() { Runtime.UpdateFrequency = UpdateFrequency.%FREQUENCY%; }
public void Main(string argument, UpdateType updateSource)
{
    runs++;
    Me.CustomData = runs > 50 ? "ran over 50 times" : "";
}
"""


def tuned(
    target: float, frequency: str = "Update10", now: str = "Target", spike: int = 1
) -> str:
    """Return the script that tunes itself to a run time in milliseconds."""
    return (
        TUNED.replace("%TARGET%", str(target))
        .replace("%FREQUENCY%", frequency)
        .replace("%NOW%", now)
        .replace("%SPIKE%", str(spike))
    )


LIGHT = tuned(0.05)
SLOW = tuned(1.5)
INSTANT = tuned(12, now="Runtime.LifetimeTicks < 5400 ? 0.1 : Target")
SHARE = tuned(0.6)


class Script(NamedTuple):
    """A programmable block: its name, whose it is, what it runs and if it is on."""

    name: str
    owner: int | None
    program: str
    on: bool = True


def programmable(cell: Cell, script: Script) -> str:
    """Return a programmable block."""
    extra = (
        (owned(script.owner) if script.owner else "")
        + tag("CustomName", script.name)
        + tag("Enabled", flag(on=script.on))
        + tag("Program", html.escape(script.program, quote=False))
    )
    model = Model("MyProgrammableBlock", "LargeProgrammableBlock")
    return block(model, cell, extra, Ids.new())


def battery(cell: Cell) -> str:
    """Return a full battery."""
    extra = (
        tag("Enabled", "true")
        + tag("CurrentStoredPower", 3)
        + tag("ProducerEnabled", "true")
        + tag("MaxStoredPower", 3)
    )
    model = Model("BatteryBlock", "LargeBlockBatteryBlock")
    return block(model, cell, extra, Ids.new())


def pb_grid(name: str, at: Point, *scripts: Script) -> str:
    """Return a static grid with a battery and these programmable blocks."""
    parts = [armor((x, 0, 0)) for x in range(len(scripts) + 2)]
    parts.append(battery((0, 1, 0)))
    parts += [programmable((x, 1, 0), item) for x, item in enumerate(scripts, 1)]
    return Grid(name, at, parts, static=True).xml()


def zone(name: str, at: Point, allowed: str) -> str:
    """Return a safe zone."""
    return typed(
        "EntityBase",
        "SafeZone",
        "<SubtypeName />"
        + tag("EntityId", Ids.new())
        + tag("PersistentFlags", "InScene")
        + placed(at)
        + tag("Radius", 30)
        + tag("Enabled", "true")
        + tag("AllowedActions", allowed)
        + tag("Shape", "Sphere")
        + tag("DisplayName", name),
    )


def row_at(row: int) -> Point:
    """Return where a row of programmable blocks sits."""
    return (ORIGIN[0], ORIGIN[1], ORIGIN[2] + ROW_Z + row * SPACING)


def programmable_objects() -> list[str]:
    """Return every programmable grid and safe zone, as sector objects."""
    player, recent = OLD_PLAYER, RECENT_PLAYER
    average = tuned(0.6, "Update1")
    outlier = tuned(0.1, "Update1", spike=20)
    combined = [Script(f"pb-combined-{i}", COMBINED, SHARE) for i in range(1, 7)]
    timed = [
        Script(f"pb-{often.lower()}", recent, COUNTS.replace("%FREQUENCY%", often))
        for often in ("Update1", "Update10", "Update100")
    ]
    return [
        pb_grid(
            "pb-light",
            row_at(0),
            Script("pb-light", player, LIGHT),
            Script("pb-answers", player, ANSWERS),
        ),
        pb_grid(
            "pb-caller",
            row_at(1),
            Script("pb-caller-light", CALLER, LIGHT),
            Script("pb-caller-slow", CALLER, SLOW),
        ),
        pb_grid("pb-single", row_at(2), Script("pb-single", player, SLOW)),
        pb_grid(
            "pb-average",
            row_at(3),
            Script("pb-average", recent, average),
            Script("pb-outlier", recent, outlier),
        ),
        pb_grid("pb-instant", row_at(4), Script("pb-instant", player, INSTANT)),
        pb_grid("pb-memory", row_at(5), Script("pb-memory", player, MEMORY)),
        pb_grid("pb-hostile", row_at(6), Script("pb-hostile", recent, HOSTILE)),
        pb_grid("pb-combined", row_at(7), *combined),
        pb_grid(
            "pb-npc",
            row_at(8),
            Script("pb-npc", NPC, LIGHT),
            Script("pb-npc-off", NPC, SELF_ON, on=False),
        ),
        pb_grid("pb-unowned", row_at(9), Script("pb-unowned", None, LIGHT)),
        pb_grid("pb-off", row_at(10), Script("pb-off", player, SELF_ON, on=False)),
        pb_grid("pb-fault", row_at(11), Script("pb-fault", player, FAULT)),
        pb_grid("pb-timed", row_at(12), *timed),
        pb_grid(
            "pb-zone-safe",
            row_at(13),
            Script("pb-zone-slow", player, SLOW),
            Script("pb-zone-instant", player, INSTANT),
        ),
        zone("zone-safe", row_at(13), "Shooting Drilling Welding Grinding"),
        pb_grid("pb-zone-open", row_at(14), Script("pb-zone-open", player, SLOW)),
        zone("zone-open", row_at(14), "Damage Shooting Drilling Welding Grinding"),
        pb_grid("pb-storage", row_at(15), Script("pb-storage", player, STORAGE)),
    ]


# ---- The save


class Moon(NamedTuple):
    """A moon: its object in the save, where its centre is and how big it is."""

    planet: str
    centre: Point
    radius: float


def find(pattern: str, text: str) -> re.Match[str]:
    """Return the first match, or raise ValueError when the game's save has changed."""
    match = re.search(pattern, text, re.DOTALL)
    if match is None:
        message = f"the game's save has nothing like {pattern}"
        raise ValueError(message)
    return match


def read_moon(text: str) -> Moon:
    """Return the moon of the game's Moon Base save."""
    planet = find(
        r'<MyObjectBuilder_EntityBase xsi:type="MyObjectBuilder_Planet">'
        r".*?</MyObjectBuilder_EntityBase>",
        text,
    ).group(0)
    corner = find(
        r'<Position x="([-\d.]+)" y="([-\d.]+)" z="([-\d.]+)"',
        planet,
    )
    # A save holds a planet's lowest corner, not its centre. Its size is the first
    # power of two that fits it.
    hills = float(
        find(r"<MaximumHillRadius>([\d.]+)</MaximumHillRadius>", planet).group(1)
    )
    size = 32
    while size < 2 * hills:
        size *= 2
    half = size / 2
    x, y, z = (float(corner.group(i)) + half for i in (1, 2, 3))
    radius = float(find(r"<Radius>([\d.]+)</Radius>", planet).group(1))
    return Moon(planet, (x, y, z), radius)


def add_player(
    checkpoint: str, now: str, identity_id: int, steam: int, name: str
) -> str:
    """Copy the save's only player as one who logged out moments ago."""
    item = find(
        r"<AllPlayersData>\s*<dictionary>\s*(<item>.*?</item>)",
        checkpoint,
    ).group(1)
    copy = (
        item.replace(str(OLD_PLAYER_STEAM), str(steam))
        .replace(str(OLD_PLAYER), str(identity_id))
        .replace("LivePlayer", name)
    )
    identity = tag(
        "MyObjectBuilder_Identity",
        tag("IdentityId", identity_id)
        + tag("DisplayName", name)
        + tag("CharacterEntityId", 0)
        + tag("Model", "Default_Astronaut")
        + tag("BlockLimitModifier", 0)
        + tag("LastLoginTime", now)
        + tag("LastLogoutTime", now),
    )
    end = "</Identities>"
    return checkpoint.replace(item, item + copy, 1).replace(end, identity + end, 1)


def server_settings(text: str) -> str:
    """Return a save's settings, changed for a server.

    An Empty World save says OFFLINE, where everyone is an Owner. Trash removal is off
    because it deletes small grids far from a player.
    """
    return text.replace(
        tag("OnlineMode", "OFFLINE"),
        tag("OnlineMode", "PRIVATE") + tag("TrashRemovalEnabled", "false"),
    )


def make_checkpoint(text: str, now: str) -> str:
    """Return the Empty World's checkpoint with the test's players."""
    text = server_settings(text)
    text = re.sub(
        r"<ControlledEntities>.*?</ControlledEntities>",
        "<ControlledEntities><dictionary /></ControlledEntities>",
        text,
        flags=re.DOTALL,
    )
    text = text.replace(
        tag("CameraController", "Entity"), tag("CameraController", "Spectator")
    )
    text = re.sub(
        r"<CharacterEntityId>\d+</CharacterEntityId>", tag("CharacterEntityId", 0), text
    )
    text = re.sub(r"<ClientId>\d+</ClientId>", tag("ClientId", OLD_PLAYER_STEAM), text)
    text = text.replace("Skinface", "LivePlayer")
    text = text.replace(tag("Connected", "true"), tag("Connected", "false"))
    for identity, steam, name in ADDED_PLAYERS:
        text = add_player(text, now, identity, steam, name)
    last_login = "</LastLoginTime>\n"
    identity_end = "    </MyObjectBuilder_Identity>"
    logged_out = tag("LastLogoutTime", "2016-12-19T15:09:41")
    text = text.replace(
        last_login + identity_end,
        f"{last_login}      {logged_out}\n{identity_end}",
    )
    return re.sub(
        r"<NonPlayerIdentities\s*/>|<NonPlayerIdentities>.*?</NonPlayerIdentities>",
        tag("NonPlayerIdentities", tag("long", NPC)),
        text,
        flags=re.DOTALL,
    )


def make_sector(text: str, moon: Moon) -> str:
    """Return the Empty World's sector with the test's objects in place of its own."""
    objects = moon.planet + "".join(grids(moon) + programmable_objects())
    return re.sub(
        r"<SectorObjects>.*</SectorObjects>",
        lambda _: tag("SectorObjects", objects),
        text,
        flags=re.DOTALL,
    )


def build(empty_world: Path, moon_sector: Path, out: Path) -> tuple[int, int]:
    """Write the save to out, from copies of the game's own saves.

    Return how many grids and programmable blocks it has.
    """
    Ids.last = FIRST_ID
    out.mkdir(parents=True, exist_ok=True)
    moon = read_moon(moon_sector.read_text(encoding="utf-8"))
    sector = make_sector((empty_world / SECTOR).read_text(encoding="utf-8"), moon)
    now = dt.datetime.now().astimezone().astimezone().strftime("%Y-%m-%dT%H:%M:%S")
    checkpoint = make_checkpoint(
        (empty_world / CHECKPOINT).read_text(encoding="utf-8"), now
    )
    config = server_settings((empty_world / CONFIG).read_text(encoding="utf-8"))
    for name, text in ((SECTOR, sector), (CHECKPOINT, checkpoint), (CONFIG, config)):
        (out / name).write_text(text, encoding="utf-8", newline="\n")
    # The moon's terrain lives in files of their own beside the save.
    for terrain in empty_world.glob("*.vx2"):
        shutil.copy(terrain, out)
    return (
        sector.count('MyObjectBuilder_CubeGrid"'),
        sector.count("MyObjectBuilder_MyProgrammableBlock"),
    )


def main(arguments: Sequence[str]) -> int:
    """Build the world the command line asks for."""
    try:
        empty_world, moon_sector, out = map(Path, arguments)
    except ValueError:
        sys.stderr.write(f"{__doc__}\n")
        return 1
    grid_count, script_count = build(empty_world, moon_sector, out)
    made = f"{grid_count} grids, {script_count} programmable blocks"
    sys.stdout.write(f"world written to {out}: {made}\n")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
