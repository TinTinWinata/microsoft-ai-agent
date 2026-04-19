from __future__ import annotations

import asyncio
import logging
import os
from datetime import datetime, timezone
from pathlib import Path
from typing import Annotated
from zoneinfo import ZoneInfo

from dotenv import load_dotenv
from opentelemetry import metrics, trace
from opentelemetry.instrumentation.httpx import HTTPXClientInstrumentor
from pydantic import Field

from agent_framework import Agent
from agent_framework.observability import configure_otel_providers
from agent_framework.openai import OpenAIChatCompletionClient

load_dotenv(Path(__file__).resolve().parent / ".env")

SERVICE_NAME = "MicrosoftAgentPocPython"
OTLP_ENDPOINT = "http://localhost:4317"
_vllm_base = os.environ.get("VLLM_BASE_URL", "").strip()
if not _vllm_base:
    raise RuntimeError(
        "Set environment variable VLLM_BASE_URL to your OpenAI-compatible API base URL "
        "(for example http://localhost:8000/v1)."
    )
VLLM_BASE_URL = _vllm_base
VLLM_MODEL = "Qwen/Qwen3-14B-AWQ"


def get_current_time(
    location: Annotated[str, Field(description="Timezone or location to get current time for.")],
) -> str:
    """Get the current time for a given timezone or location."""
    try:
        tz = ZoneInfo(location)
        return f"The current time in {location} is {datetime.now(tz):%Y-%m-%d %H:%M:%S}."
    except Exception:
        return f"The current time is {datetime.now(timezone.utc):%Y-%m-%d %H:%M:%S} UTC."


async def main() -> None:
    os.environ.setdefault("OTEL_SERVICE_NAME", SERVICE_NAME)
    os.environ.setdefault("OTEL_EXPORTER_OTLP_ENDPOINT", OTLP_ENDPOINT)
    os.environ.setdefault("OTEL_EXPORTER_OTLP_PROTOCOL", "grpc")

    configure_otel_providers()
    HTTPXClientInstrumentor().instrument()

    logging.basicConfig(level=logging.INFO)

    # vLLM: use chat/completions; Responses API does not support tools the same way.
    chat_client = OpenAIChatCompletionClient(
        model=VLLM_MODEL,
        api_key="EMPTY",
        base_url=VLLM_BASE_URL,
    )

    agent = Agent(
        client=chat_client,
        instructions="You are a friendly assistant. Keep your answers brief.",
        name="MicrosoftAgentPoc",
        tools=[get_current_time],
    )

    stream = agent.run("What is the current time.", stream=True)
    async for update in stream:
        text = update.text
        if text:
            print(text, end="", flush=True)
    print()

    trace.get_tracer_provider().force_flush()
    metrics.get_meter_provider().force_flush()


if __name__ == "__main__":
    asyncio.run(main())
