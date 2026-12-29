import hashlib
from collections import defaultdict, deque
from datetime import date

from fund_capture.shared.cvm_catalog import company_register, portfolio_files, reference_forms, registration_forms
from fund_capture.shared.months import end_of_month
from tests.support import company_excerpt
from tests.support.cda_excerpt import CdaExcerpt
from tests.support.local_server import Answer, Request


class FakeCvm:
    """Answers like the server of CVM: conditional requests, missing files, errors and cut transfers."""

    def __init__(self) -> None:
        #: Names of the files that were sent, in order.
        self.sent: list[str] = []
        self.not_modified_count = 0
        self._files: dict[str, bytes] = {}
        self._problems: defaultdict[str, deque[Answer]] = defaultdict(deque)

    def publish(self, name: str, content: bytes) -> None:
        self._files[name] = content

    def publish_month(self, month: date, excerpt: CdaExcerpt) -> None:
        self.publish(f"cda_fi_{month:%Y%m}.zip", excerpt.move_to(month).to_zip())

    def publish_excerpts(self, today: date) -> None:
        """Everything that the program asks for on this day. The same funds deliver the same assets in every month."""
        for age in range(1, len(portfolio_files(today)) + 1):
            self.publish_month(end_of_month(today, -age), CdaExcerpt())
        self.publish(company_register().name, company_excerpt.register())
        for file in registration_forms(today):
            self.publish(file.name, company_excerpt.registration_forms())
        for file in reference_forms(today):
            self.publish(file.name, company_excerpt.reference_forms())

    def remove(self, name: str) -> None:
        del self._files[name]

    def fail_next(self, name: str, status: int, times: int = 1) -> None:
        self._problems[name].extend([Answer(status, b"<h1>\n  Try later\n</h1>")] * times)

    def cut_next_transfer(self, name: str) -> None:
        self._problems[name].append(Answer(200, self._files[name], is_cut=True))

    def answer_nothing(self) -> None:
        """From now on, the server is down."""
        for name in self._files:
            self.fail_next(name, 503, times=4)

    def forget_requests(self) -> None:
        self.sent.clear()
        self.not_modified_count = 0

    def answer(self, request: Request) -> Answer:
        name = request.path.rpartition("/")[2]
        if self._problems[name]:
            return self._problems[name].popleft()
        content = self._files.get(name)
        if content is None:
            return Answer(404)
        etag = f'"{hashlib.sha256(content).hexdigest()[:12]}"'
        if request.headers.get("If-None-Match") == etag:
            self.not_modified_count += 1
            return Answer(304)
        self.sent.append(name)
        return Answer(200, content, {"ETag": etag})
