"""Exercise retries whose original device expired before the pointer was published."""
from contextlib import ExitStack, nullcontext
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
import uuid

import issue_schedule as issuer
import launch_demo as launch
import trusted_phone as phone


class PendingGrantTests(unittest.TestCase):
    def test_lost_response_network_failure_and_expired_replay(self):
        with TemporaryDirectory() as temp, ExitStack() as mocks:
            base = Path(temp)
            config = base / 'config.json'
            original_file = base / 'old.txt'
            booking = str(uuid.uuid4())
            origin = 'https://localhost'
            original_file.write_text(f"{origin}/calendar#token={'1' * 64}&booking={booking}", encoding='utf8')
            old = phone.read_link(original_file, 'schedule')
            settings = {'listenPort': 3, 'schedulePort': 4, 'scheduleInviteFile': str(original_file)}
            services = {kind: (['test'], {}, 0) for kind in ('schedule', 'bridge')}
            mocks.enter_context(patch.object(launch, 'plan', return_value=(settings, {'schedule': old}, services, base)))
            mocks.enter_context(patch.object(launch, 'launch_lock', return_value=nullcontext()))
            mocks.enter_context(patch.object(launch, 'load', return_value={'scheduleRoot': str(base)}))
            mocks.enter_context(patch.object(launch, 'listener', return_value=object()))
            mocks.enter_context(patch.object(launch, 'owned', return_value=True))
            mocks.enter_context(patch.object(phone, 'trusted_origin', return_value=origin))
            mocks.enter_context(patch.object(issuer, 'private_directory'))
            grant = mocks.enter_context(patch.object(issuer, 'issue', side_effect=[TimeoutError(), '2' * 64, '2' * 64, '3' * 64]))
            mocks.enter_context(patch.object(issuer, 'check_booking', side_effect=['expired', 'expired', OSError(), 'expired', 'expired', 'expired', 'ready', 'ready']))
            pointer = base / 'current-schedule-invite.json'
            journal = base / 'schedule-issuance.json'
            with self.assertRaises(TimeoutError):
                issuer.activate(config, base)
            first_operation = issuer.read_json(journal)['operation']
            self.assertFalse(list(base.glob('schedule-invite-*.txt')))
            with self.assertRaises(OSError):
                issuer.activate(config, base)
            with self.assertRaisesRegex(RuntimeError, '已过期'):
                issuer.activate(config, base)
            self.assertEqual('expired', issuer.read_json(journal)['state'])
            self.assertFalse(pointer.exists())
            issuer.activate(config, base)
            issuer.activate(config, base)
            operations = [call.args[2] for call in grant.call_args_list]
            self.assertEqual([first_operation] * 3, operations[:3])
            self.assertNotEqual(first_operation, operations[3])
            self.assertEqual(4, len(operations))
            self.assertEqual({'booking': booking, 'operation': operations[3]}, issuer.read_json(pointer))
            self.assertEqual(2, len(list(base.glob('schedule-invite-*.txt'))))
            self.assertEqual(old, phone.read_link(original_file, 'schedule'))
