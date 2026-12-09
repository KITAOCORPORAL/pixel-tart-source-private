"""Prepare just one verified TIFF in a fresh, isolated project."""
import hashlib
import json
import shutil
import sys
import uuid
from pathlib import Path
from PIL import Image

EXPECTED_PHOTO = '0da1bf38e42b0b76aee28f2b9a0af013ceff4cb9c46102128732d0626d667c6f'
EXPECTED_WORKFILE = 'd95f56c6d4e077129dc78a4bc3ceafb4f39bb2c940baac97a6d010a40909101b'


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def prepare(root, photo, workfile=None):
    if digest(photo) != EXPECTED_PHOTO:
        raise ValueError('Authorized TIFF identity differs')
    if workfile is not None and digest(workfile) != EXPECTED_WORKFILE:
        raise ValueError('Expected original frozen single-target workfile')
    with Image.open(photo) as image:
        if image.format != 'TIFF' or image.mode != 'RGB' or image.size != (7752, 5184) or tuple(image.tag_v2[258]) != (16, 16, 16):
            raise ValueError('Expected 7752 x 5184 RGB16 TIFF')
    root.mkdir(parents=True, exist_ok=False)
    for name in ['material', 'runtime', 'runtime-local', 'runtime-temp', 'runtime/Projects']:
        (root / name).mkdir()
    dest = root / 'material' / 'company-copy.tif'
    shutil.copyfile(photo, dest)
    if digest(dest) != EXPECTED_PHOTO:
        raise ValueError('Failed copying verified TIFF')
    project = str(uuid.uuid4())
    if workfile is None:
        template = (Path(__file__).with_name('recipe.json')).read_text(encoding='utf-8')
        replacements = {k: str(uuid.uuid4()) for k in ['TARGET','ORIGINAL','ADJUSTED','EXPOSURE']}
        replacements.update(PROJECT=project, INPUT=str(dest.resolve()), INPUT_SHA=EXPECTED_PHOTO)
        for key, value in replacements.items():
            template = template.replace(json.dumps(key), json.dumps(value))
        doc = json.loads(template)
    else:
        doc = json.loads(workfile.read_bytes())
    target, = doc['targets']
    if target['id'] != doc['activeTargetId'] or target['sourceHash'] != EXPECTED_PHOTO:
        raise ValueError('Single-target binding mismatch')
    doc['workflowProjectId'] = project
    target['path'] = str(dest.resolve())
    def write(name, obj):
        (root / name).write_text(json.dumps(obj, ensure_ascii=False), encoding='utf-8')
    write('work.ptstudio.json', doc)
    (root / 'project-id.txt').write_text(project)
    write('runtime/Projects/projects.json', [{'Id':project, 'Name':'TIFF split verification', 'SourceDirectories':[str(dest.parent.resolve())]}])
    write('runtime/settings.json', dict(WindowWidth=1600, WindowHeight=886, WindowLeft=15, WindowTop=15, onboardingCompleted=True, onboardingVersion='2.3.0'))
    write('fixture.json', {'sourceSha256':EXPECTED_PHOTO, 'mode':'archived-workfile' if workfile else 'portable-recipe', 'targets':1, 'dimensions':[7752,5184], 'channelBits':[16,16,16]})


if __name__ == '__main__':
    prepare(*map(Path, sys.argv[1:]))
