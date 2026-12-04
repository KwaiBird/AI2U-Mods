"""Read-only contract check against the extracted native scenes (no Unity process)."""
import json
import pathlib
import re
import sys
import hashlib

assets = pathlib.Path(sys.argv[1])
# Fixed alignment measurements are tied to this extracted native texture, not user guide lines.
pause_texture = assets / "Texture2D/paused-screen_frame.png"
assert hashlib.sha256(pause_texture.read_bytes()).hexdigest() == "1ba001f7f482512cf5b2c102fc4e33b2b01c41a7bd698b9697a6641dfdcd2c8d"
paper_texture = assets / "Texture2D/Top_NoteFrame.png"
assert hashlib.sha256(paper_texture.read_bytes()).hexdigest() == "42b0586f4e4b4ac6b566bf0ade093f366ac1e9bdcc4aa41ff3d007248b3127f7"
paper_sprite = (assets / "Sprite/Top_NoteFrame.asset").read_text(encoding="utf-8-sig")
assert "width: 508" in paper_sprite and "height: 515" in paper_sprite and "m_SpriteAtlas: {fileID: 0}" in paper_sprite
script_guids = {
    name: re.search(r"guid: (\w+)", (assets / "Scripts/Assembly-CSharp" / (name + ".cs.meta")).read_text())[1]
    for name in ("UIManager_HubWorld", "UIManager_PauseMenu", "EndingIcon")
}


def parse(scene):
    text = (assets / "_Scenes" / (scene + ".unity")).read_text(encoding="utf-8-sig")
    blocks = {m[1]: m[2] for m in re.finditer(r"^--- !u!\d+ &(\d+)\n(.*?)(?=^--- !u!|\Z)", text, re.M | re.S)}
    names = {k: re.search(r"^  m_Name: (.*)", v, re.M)[1] for k, v in blocks.items() if v.startswith("GameObject:")}
    transforms = {re.search(r"m_GameObject: \{fileID: (\d+)", v)[1]: (k, v) for k, v in blocks.items() if v.startswith(("Transform:", "RectTransform:"))}
    return blocks, names, transforms


def ref(block, field):
    return re.search(r"^  " + field + r": \{fileID: (\d+)", block, re.M)[1]


def components(blocks, name):
    return {k: v for k, v in blocks.items() if "guid: " + script_guids[name] in v}


blocks, names, transforms = parse("GameState_HubWorld")
hub, = components(blocks, "UIManager_HubWorld").values()
ids = re.findall(r"fileID: (\d+)", hub.split("  m_endingIcons:\n")[1].split("  levelDescriptionText:")[0])
assert len(ids) == 12
parents = set()
for index, cid in enumerate(ids):
    icon = blocks[cid]
    assert int(re.search(r"m_endingID: (\d+)", icon)[1]) == index
    go = ref(icon, "m_GameObject")
    parents.add(ref(transforms[go][1], "m_Father"))
assert len(parents) == 1
grid_id = parents.pop()
grid = blocks[grid_id]
panel_id = ref(grid, "m_Father")
panel_go = ref(blocks[panel_id], "m_GameObject")
assert names[ref(grid, "m_GameObject")] == "Ending Icons Container"
assert names[panel_go] == "Ending"
panel_children = re.findall(r"^  - \{fileID: (\d+)", blocks[panel_id], re.M)
assert "Ending_Title" in [names[ref(blocks[x], "m_GameObject")] for x in panel_children]
frame_go = ref(blocks[ref(blocks[panel_id], "m_Father")], "m_GameObject")
frame_images = [blocks[cid] for cid in re.findall(r"component: \{fileID: (\d+)", blocks[frame_go])
                if "m_Sprite:" in blocks[cid]]
assert len(frame_images) == 1 and "m_Sprite: {fileID: 21300000," in frame_images[0]
assert "guid: 2e14c918542123547a6c97612883b833" in frame_images[0]
assert names[frame_go] == "Top_Frame"
def heading_child(parent_go, name):
    parent_tid = transforms[parent_go][0]
    result, = [go for go, (tid, block) in transforms.items()
               if ref(block, "m_Father") == parent_tid and names[go] == name]
    return result

background_heading = heading_child(heading_child(frame_go, "Background_panel"), "Background_Title")
ending_heading = heading_child(panel_go, "Ending_Title")
for heading in (background_heading, ending_heading):
    star = heading_child(heading, "BlueStar_Image")
    assert any("guid: e0f7a2046e25509458c954bf2775dacf" in blocks[cid]
               for cid in re.findall(r"component: \{fileID: (\d+)", blocks[star]))
board_tid = ref(blocks[ref(blocks[panel_id], "m_Father")], "m_Father")
board_go = ref(blocks[board_tid], "m_GameObject")
assert names[board_go] == "Backgound_frame"
board_images = [blocks[cid] for cid in re.findall(r"component: \{fileID: (\d+)", blocks[board_go])
                if "m_Sprite:" in blocks[cid]]
assert len(board_images) == 1 and "m_Sprite: {fileID: 21300000," in board_images[0]
clipboard_tid = ref(blocks[board_tid], "m_Father")
clipboard_children = re.findall(r"^  - \{fileID: (\d+)", blocks[clipboard_tid], re.M)
clip_go, = [ref(blocks[x], "m_GameObject") for x in clipboard_children
            if names[ref(blocks[x], "m_GameObject")] == "Clip"]
clip_images = [blocks[cid] for cid in re.findall(r"component: \{fileID: (\d+)", blocks[clip_go])
               if "m_Sprite:" in blocks[cid]]
assert len(clip_images) == 1 and "m_Sprite: {fileID: 21300000," in clip_images[0]

# Footer fit fixture must track the real entrance hierarchy, including the duplicate
# obsolete Start container. Boundaries are RectTransforms, not screenshot guide lines.
def vector(block, field):
    return tuple(float(x) for x in re.search(r"^  " + field + r": \{([^}]+)", block, re.M)[1]
                 .replace("x: ", "").replace("y: ", "").replace("z: ", "").split(", "))

def near(actual, expected):
    assert len(actual) == len(expected) and all(abs(a-b) < .001 for a, b in zip(actual, expected)), (actual, expected)

near(vector(transforms[frame_go][1], "m_SizeDelta"), (290, 300))
near(vector(blocks[board_tid], "m_SizeDelta"), (316, 480))
near(vector(blocks[clipboard_tid], "m_LocalScale"), (1.6099, 1.6099, 1.6099))
equip_go = heading_child(board_go, "Equip_panel")
near(vector(transforms[equip_go][1], "m_AnchoredPosition"), (158, -395))
near(vector(transforms[equip_go][1], "m_SizeDelta"), (290, 140))
level_tid = ref(blocks[clipboard_tid], "m_Father")
level_go = ref(blocks[level_tid], "m_GameObject")
assert names[level_go] == "Page_LevelMain"
back_go = heading_child(level_go, "Back Button")
near(vector(transforms[back_go][1], "m_SizeDelta"), (81, 46))
near(vector(transforms[back_go][1], "m_AnchoredPosition"), (-116, -62))
start_go, = [go for go in names if names[go] == "Start Game Button" and
             ref(blocks[ref(transforms[go][1], "m_Father")], "m_Father") == level_tid and
             vector(blocks[ref(transforms[go][1], "m_Father")], "m_AnchorMin") == (1, 0)]
start_tid = ref(transforms[start_go][1], "m_Father")
near(vector(blocks[start_tid], "m_AnchoredPosition"), (-308, 79))
near(vector(blocks[start_tid], "m_SizeDelta"), (275, 62))
action_sprite=(assets / "Sprite/main-button_light_0.asset").read_text(encoding="utf-8-sig")
assert "width: 512" in action_sprite and "height: 133" in action_sprite
assert "m_Border: {x: 52.480778, y: 28.032785, z: 52.48081, w: 28.032785}" in action_sprite
start_images=[blocks[cid] for cid in re.findall(r"component: \{fileID: (\d+)", blocks[start_go]) if "m_Sprite:" in blocks[cid]]
assert len(start_images)==1 and "guid: a2db232223856044b948ba9d32499111" in start_images[0]
assert "m_Type: 1" in start_images[0] and "m_PixelsPerUnitMultiplier: 6.84" in start_images[0]


def is_descendant(go):
    while go in transforms:
        if go == panel_go:
            return True
        father = ref(transforms[go][1], "m_Father")
        if father not in blocks:
            return False
        go = ref(blocks[father], "m_GameObject")
    return False


for cid in ids:
    for field in ("m_ImgIcon", "m_ImgDescriptionContainer", "m_TxtDescriptionLocalize"):
        assert is_descendant(ref(blocks[ref(blocks[cid], field)], "m_GameObject")), (cid, field)

catalog = hub.split("  endingIconProperties:\n")[1].split("  levelDescriptions:")[0]
counts = []
for level, entry in zip((1, 2, 3, 4, 99), catalog.split("  - sprites:\n")[1:]):
    sprites, descriptions = entry.split("    descriptions:\n")
    sprite_count = len(re.findall(r"guid:", sprites))
    terms = re.findall(r"^    - ?(.*)", descriptions, re.M)
    assert sprite_count == len(terms)
    counts.append({"level": level, "slots": len(terms), "visible": sum(bool(x) for x in terms),
                   "hidden_ids": [i for i, x in enumerate(terms) if not x]})
assert [x["visible"] for x in counts] == [5, 7, 8, 8, 11]

anchors = []
for scene in ("GameState_L1", "GameState_L2", "GameState_L3", "GameState_L4", "GameState_Final"):
    blocks, names, transforms = parse(scene)
    pause, = components(blocks, "UIManager_PauseMenu").values()
    pause_go = ref(pause, "pauseMenu")
    pause_tid = transforms[pause_go][0]
    page_go, = [go for go, (tid, block) in transforms.items() if ref(block, "m_Father") == pause_tid and names[go] == "PageBG"]
    assert transforms[page_go][1].startswith("RectTransform:")
    page_images = [blocks[cid] for cid in re.findall(r"component: \{fileID: (\d+)", blocks[page_go])
                   if "m_Sprite:" in blocks[cid]]
    assert len(page_images) == 1 and "guid: 535376e4cc6ee76459c1bfac54f3fd20" in page_images[0]
    assert "m_Type: 0" in page_images[0] and "m_PreserveAspect: 1" in page_images[0]
    confirmations = [go for go, (tid, block) in transforms.items()
                     if ref(block, "m_Father") == pause_tid and names[go].startswith("ConfirmPage_")]
    assert confirmations
    for confirmation in confirmations:
        assert any(ref(block, "m_Father") == transforms[confirmation][0] and names[go] == "BG"
                   for go, (tid, block) in transforms.items())
    # The panel renders outside PageBG; a clipping component on the page would hide it.
    for cid in re.findall(r"component: \{fileID: (\d+)", blocks[page_go]):
        assert "m_ShowMaskGraphic:" not in blocks[cid]
        assert "m_Softness:" not in blocks[cid]
    def child_of(parent_go, child_name):
        parent_tid = transforms[parent_go][0]
        result, = [go for go, (tid, block) in transforms.items()
                   if ref(block, "m_Father") == parent_tid and names[go] == child_name]
        return result
    resume_go = child_of(child_of(page_go, "ButtonGroup"), "Button_Resume")
    resume_components = [blocks[cid] for cid in re.findall(r"component: \{fileID: (\d+)", blocks[resume_go])]
    resume_button, = [x for x in resume_components if "m_Interactable:" in x and "m_TargetGraphic:" in x]
    assert "m_Sprite:" in blocks[ref(resume_button, "m_TargetGraphic")]
    text_go = child_of(resume_go, "Text")
    assert any("m_fontAsset:" in blocks[cid] for cid in re.findall(r"component: \{fileID: (\d+)", blocks[text_go]))
    anchors.append(scene + "/PauseMenu/PageBG")

print(json.dumps({"result": "PASS", "catalogs": counts, "anchors": anchors,
                  "native_icon_reference_ids": list(range(12)), "cloned_icon_references": "all local to Ending panel",
                  "background": "Hub Top_Frame paper, Backgound_frame blue board and sibling Clip native sprites",
                  "buttons": "Resume button Image and TMP label found in all five stages"}, indent=2))
