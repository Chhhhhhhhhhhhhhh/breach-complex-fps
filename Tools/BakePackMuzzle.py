"""Bake the tactical particle variants before running PackEffectsBuilder.Bake.

Clamp the mesh UV before raising it to a fractional power on D3D. Only
build-local copies are modified. All texture references remain shared.
"""
import copy
import json
import re
import uuid
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[1]
VFX = PROJECT / 'Assets/KINEMATION/TacticalShooterPack/VFX'
DEST = PROJECT / 'Assets/Resources/TacticalFPS/Particles'


def clamp_uv(text):
    objects = []
    text = text.strip()
    while text:
        entry, end = json.JSONDecoder().raw_decode(text)
        objects.append(entry)
        text = text[end:].lstrip()
    graph = objects[0]
    by_id = {o['m_ObjectId']: o for o in objects}
    wire, = [e for e in graph['m_Edges']
             if e['m_InputSlot']['m_SlotId'] == 0
             and by_id[e['m_InputSlot']['m_Node']['m_Id']]['m_Type'].endswith('.PowerNode')
             and by_id[e['m_OutputSlot']['m_Node']['m_Id']]['m_Type'].endswith('.SplitNode')]
    power = by_id[wire['m_InputSlot']['m_Node']['m_Id']]
    node = copy.deepcopy(next(o for o in objects if o['m_Type'].endswith('.SaturateNode')))
    node['m_ObjectId'] = 'bd6a29953b124c128e0d26cbe79d26c6'
    pos = node['m_DrawState']['m_Position']
    dest_pos = power['m_DrawState']['m_Position']
    pos['x'], pos['y'] = dest_pos['x'] - 170, dest_pos['y'] - 70
    new_ids = ('1ee216c52189461cb6b50d79bc13e353', '1237345c4afd428ab1dfeea468cbda46')
    for n, slot in enumerate(node['m_Slots']):
        value = copy.deepcopy(by_id[slot['m_Id']])
        assert value['m_Id'] == n
        value['m_ObjectId'] = slot['m_Id'] = new_ids[n]
        objects.append(value)
    objects.append(node)
    reference = {'m_Id': node['m_ObjectId']}
    graph['m_Nodes'].append(reference)
    graph['m_Edges'].append({'m_OutputSlot': {'m_Node': reference, 'm_SlotId': 1},
                             'm_InputSlot': wire['m_InputSlot']})
    wire['m_InputSlot'] = {'m_Node': reference, 'm_SlotId': 0}
    return '\n\n'.join(json.dumps(o, indent=4) for o in objects) + '\n'


def bake(source, name, adapt):
    target = DEST / name
    meta = Path(str(source)+'.meta').read_text()
    new_meta = Path(str(target)+'.meta')
    guid = r'(?m)^guid: ([a-f0-9]{32})$'
    original = re.search(guid, meta)[1]
    if not new_meta.exists():
        new_meta.write_text(meta.replace(original, uuid.uuid4().hex), encoding='utf8')
    replacement = re.search(guid, new_meta.read_text())[1]
    assert replacement != original
    raw = source.read_text(encoding='utf8')
    converted = adapt(raw)
    if raw == converted:
        raise ValueError(f'Missing shader or material binding: {name}')
    if not target.exists() or target.read_text(encoding='utf8') != converted:
        target.write_text(converted, encoding='utf8')
    return lambda text: text.replace(original, replacement)


if __name__ == '__main__':
    DEST.mkdir(exist_ok=True, parents=True)
    shader = bake(VFX/'Shaders/M_Muzzle.shadergraph', 'FieldMuzzle.shadergraph', clamp_uv)
    material = bake(VFX/'Shaders/M_Muzzle_Flash.mat', 'FieldMuzzle.mat',
                    lambda text: shader(text).replace('m_Name: M_Muzzle_Flash', 'm_Name: FieldMuzzle'))
    flashes = sorted(VFX.glob('Particle Systems/Muzzle/*/*.prefab'))
    assert len(flashes) == 9
    for flash in flashes:
        bake(flash, flash.name, material)
    print("Baked nine local muzzle presets with bounded texture coordinates.")
