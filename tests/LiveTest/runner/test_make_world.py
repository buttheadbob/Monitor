# Copyright (c) 2026 SentorX
"""Tests of the world the live test runs."""

from __future__ import annotations

import re
from typing import TYPE_CHECKING

from . import expect, make_world

if TYPE_CHECKING:
    from pathlib import Path

PLANET = (
    '<MyObjectBuilder_EntityBase xsi:type="MyObjectBuilder_Planet">'
    '<Position x="100" y="200.5" z="-300" />'
    "<Radius>9500</Radius><MaximumHillRadius>9785</MaximumHillRadius>"
    "</MyObjectBuilder_EntityBase>"
)
SECTOR = "<Sector><SectorObjects>old</SectorObjects></Sector>"
SETTINGS = "<OnlineMode>OFFLINE</OnlineMode>"
CHECKPOINT = f"""<Checkpoint>{SETTINGS}
<ControlledEntities><item>1</item></ControlledEntities>
<CameraController>Entity</CameraController>
<CharacterEntityId>42</CharacterEntityId>
<AllPlayersData>
  <dictionary>
    <item><ClientId>7</ClientId><Id>{make_world.OLD_PLAYER}</Id>
    <Name>Skinface</Name><Connected>true</Connected></item>
  </dictionary>
</AllPlayersData>
<Identities>
    <MyObjectBuilder_Identity>
      <LastLoginTime>2016</LastLoginTime>
    </MyObjectBuilder_Identity>
</Identities>
<NonPlayerIdentities />
</Checkpoint>"""


def written(folder: Path) -> tuple[Path, tuple[int, int]]:
    """Build a world from small stand-ins for the game's saves."""
    game = folder / "game"
    game.mkdir()
    texts = {
        make_world.SECTOR: SECTOR,
        make_world.CHECKPOINT: CHECKPOINT,
        make_world.CONFIG: SETTINGS,
        "moon.sbs": f"<Other />{PLANET}<Other />",
        "Moon.vx2": "terrain",
    }
    for name, text in texts.items():
        (game / name).write_text(text, encoding="utf-8")
    out = folder / "out"
    return out, make_world.build(game, game / "moon.sbs", out)


def test_the_world_has_its_grids_and_programmable_blocks(tmp_path: Path) -> None:
    """The README names these two counts."""
    _, counts = written(tmp_path)
    expect.equal(counts, (39, 28))


def test_every_file_of_the_save_is_written(tmp_path: Path) -> None:
    """A save without the moon's terrain would not load."""
    out, _ = written(tmp_path)
    names = [make_world.SECTOR, make_world.CHECKPOINT, make_world.CONFIG, "Moon.vx2"]
    expect.equal(sorted(path.name for path in out.iterdir()), sorted(names))


def test_no_two_entities_share_an_id(tmp_path: Path) -> None:
    """The world's own objects each have an id of their own."""
    out, _ = written(tmp_path)
    text = (out / make_world.SECTOR).read_text(encoding="utf-8")
    ids = re.findall(r"<EntityId>(\d+)</EntityId>", text)
    expect.true(ids, "the sector should have entities")
    expect.equal(len(ids), len(set(ids)))


def test_both_halves_of_a_pair_name_each_other() -> None:
    """A rotor has its head's id, and the head has the rotor's."""
    parent, sub = make_world.rotor_pair("a", "b", make_world.ORIGIN, 1)
    top = make_world.find(r"<TopBlockId>(\d+)<", parent).group(1)
    base = make_world.find(r"<ParentEntityId>(\d+)<", sub).group(1)
    expect.true(f"<EntityId>{top}</EntityId>" in sub, "the head should be on the sub")
    expect.true(f"<EntityId>{base}</EntityId>" in parent, "the rotor should hold it")


def test_the_old_objects_are_replaced_and_the_moon_is_kept(tmp_path: Path) -> None:
    """Only the test's own objects and the moon are in the sector."""
    out, _ = written(tmp_path)
    text = (out / make_world.SECTOR).read_text(encoding="utf-8")
    expect.true("<SectorObjects>old" not in text, "the old objects should be gone")
    expect.equal(text.count("MyObjectBuilder_Planet"), 1)


def test_a_moon_is_placed_by_its_centre() -> None:
    """9785 m of hills needs a cube of 32768 m, so the centre is 16384 m in."""
    moon = make_world.read_moon(PLANET)
    expect.equal(moon.centre, (16484.0, 16584.5, 16084.0))
    expect.equal(moon.radius, 9500.0)


def test_a_changed_save_is_refused() -> None:
    """A save with no moon stops the build with a reason."""
    error = expect.raises(ValueError, lambda: make_world.read_moon("<Sector />"))
    expect.true("has nothing like" in str(error), "the reason should be given")


def test_the_players_are_added_and_nobody_is_connected(tmp_path: Path) -> None:
    """Each player is in the save once as a player and once as an identity."""
    out, _ = written(tmp_path)
    text = (out / make_world.CHECKPOINT).read_text(encoding="utf-8")
    for identity, _, name in make_world.ADDED_PLAYERS:
        expect.equal(text.count(f"<Id>{identity}</Id>"), 1)
        expect.equal(text.count(f"<DisplayName>{name}</DisplayName>"), 1)
    expect.true("Skinface" not in text, "the old name should be gone")
    expect.true("<Connected>true" not in text, "nobody should be connected")
    expect.true(f"<long>{make_world.NPC}</long>" in text, "the pirates should be NPCs")


def test_the_settings_are_a_server_s(tmp_path: Path) -> None:
    """Both files that hold the settings say the same."""
    out, _ = written(tmp_path)
    changed = (
        "<OnlineMode>PRIVATE</OnlineMode>"
        "<TrashRemovalEnabled>false</TrashRemovalEnabled>"
    )
    for name in (make_world.CHECKPOINT, make_world.CONFIG):
        text = (out / name).read_text(encoding="utf-8")
        expect.true(changed in text, f"{name} should have a server's settings")


def test_a_script_is_escaped_and_filled_in() -> None:
    """A script is XML text, and none of its placeholders may be left."""
    script = make_world.tuned(0.1, "Update1", spike=20)
    for name in ("%TARGET%", "%FREQUENCY%", "%NOW%", "%SPIKE%"):
        expect.true(name not in script, f"{name} should be filled in")
    block = make_world.programmable(
        (0, 0, 0), make_world.Script("a", None, "x < 1 && y", on=False)
    )
    escaped = "<Program>x &lt; 1 &amp;&amp; y</Program>"
    expect.true(escaped in block, "the script should be escaped")
    expect.true("<Enabled>false</Enabled>" in block, "the block should be off")
    expect.true("<Owner>" not in block, "the block should be nobody's")


def test_the_command_line_needs_three_paths(tmp_path: Path) -> None:
    """Anything else shows how it is used."""
    expect.equal(make_world.main([str(tmp_path)]), 1)
