"""Compatibility entry: build only; no hidden scenario execution."""
import json
from publish_desktop import publish as build

def publish():return build('linux-x64')
if __name__=='__main__':print(json.dumps(publish(),indent=2))
