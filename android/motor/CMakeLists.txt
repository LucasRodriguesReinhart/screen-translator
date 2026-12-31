# O motor de traducao, para o aparelho e (nos testes) para o proprio computador.
cmake_minimum_required(VERSION 3.22)
project(motor CXX)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
if(NOT CMAKE_BUILD_TYPE)
  set(CMAKE_BUILD_TYPE Release)
endif()

add_library(motor SHARED modelo.cpp olho.cpp balao.cpp jni.cpp)
# O tradutor e pequeno e trabalha o tempo todo: sempre com a otimizacao maxima, tambem na versao de testes.
target_compile_options(motor PRIVATE -O3 -ffast-math -fno-finite-math-only -fvisibility=hidden -fvisibility-inlines-hidden -Wall -Wextra -Wno-psabi -Wno-ignored-attributes)
if(ANDROID)
  target_link_options(motor PRIVATE -Wl,--gc-sections -Wl,-z,max-page-size=16384 -s)
else()
  find_package(JNI REQUIRED)
  target_include_directories(motor PRIVATE ${JAVA_INCLUDE_PATH} ${JAVA_INCLUDE_PATH2})
  set_target_properties(motor PROPERTIES POSITION_INDEPENDENT_CODE ON)
endif()
