FROM python:3.11-slim
WORKDIR /work
ENV MPLBACKEND=Agg OPENBLAS_NUM_THREADS=1
COPY requirements.txt .
RUN pip install --no-cache-dir --only-binary=:all: -r requirements.txt
COPY reinforcement_learning.py .
CMD ["python", "reinforcement_learning.py"]
