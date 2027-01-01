"""One reviewed publisher snapshot. This is not a switch for accepting unsigned updates."""
REVIEWED = {
    'sha': '43687217a31059adf127b0364c849af61951a457',
    'tree': '8a613226de949675cf6956834813601fb0a9b502',
    'module': 'b5af28a7f70fe42025650323d059ffbf981c95ba25af652ef7e7561b135331fe',
    'inputs': '12858a5cd905f936de2baf447443649b086ab1379e8d509fad4c8297b5e714d5',
}
TAG = 'https://github.com/Sidekick-Poe/Sidekick/releases/tag/v2026.12.9'
SOURCE = 'https://api.github.com/repos/Sidekick-Poe/Sidekick/commits/' + REVIEWED['sha']
FILE = 'Sidekick-windows-x64-Portable.zip'
URL = TAG.replace('/tag/', '/download/') + '/' + FILE
ZIP = 'sha256:0baa42ed2e5f8e437f5b0f2bde9edacbb7b19221e39201d9458a95eb9eac8d37'


def trusted(proof, publisher):
    """Preserve the actual GitHub signature status, independently of release verification."""
    if proof.get('sha') == REVIEWED['sha'] or publisher.get('release') == TAG:
        return (publisher.get('release') == TAG and publisher.get('digest') == ZIP
                and proof.get('source') == SOURCE and publisher.get('name') == FILE and publisher.get('url') == URL
                and publisher.get('bytes') == 106013627 and publisher.get('matched') is True
                and proof.get('verification') is False and proof.get('reason') == 'unsigned'
                and all(proof.get(k) == v for k, v in REVIEWED.items()))
    return proof.get('verification') is True and proof.get('reason') == 'valid'
